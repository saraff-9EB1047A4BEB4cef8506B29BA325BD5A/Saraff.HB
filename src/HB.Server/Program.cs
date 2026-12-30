using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Globalization;
using HB.Application;
using HB.Backup;
using HB.Bootstrap;
using HB.Contracts;
using HB.Domain;
using HB.Localization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Hosting.WindowsServices;

namespace HB.Server
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var app = BuildApp(args);
            try
            {
                LocalDbWarmup.EnsureStarted(app.Configuration["SystemConnectionString"]);
            }
            catch (Exception ex)
            {
                if (WindowsServiceHelpers.IsWindowsService())
                {
                    app.Logger.LogCritical(ex, "LocalDB warmup failed; service will stop.");
                    throw;
                }

                Console.Error.WriteLine("LocalDB warmup warning: " + ex.Message);
            }

            app.Run();
        }

        public static WebApplication BuildApp(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);
            builder.Host.UseWindowsService();

            var serverOptions = ServerOptions.FromConfiguration(builder.Configuration);
            if (serverOptions.HasListenUrls && string.IsNullOrWhiteSpace(builder.Configuration["urls"]))
            {
                builder.WebHost.UseUrls(serverOptions.ListenUrls!);
            }

            var backupOptions = BackupOptions.FromConfiguration(builder.Configuration);
            builder.Services.AddSingleton(backupOptions);
            builder.Services.AddSingleton<ManualBackupRunner>();
            if (backupOptions.IsConfigured)
            {
                builder.Services.AddHostedService<BackupScheduler>();
            }

            var logDirectory = builder.Configuration["LogDirectory"];
            if (!string.IsNullOrWhiteSpace(logDirectory))
            {
                builder.Logging.AddProvider(new FileLoggerProvider(logDirectory));
            }

            var connectionString = builder.Configuration["SystemConnectionString"]
                ?? "Server=(localdb)\\MSSQLLocalDB;Database=HB_Primary_System;Integrated Security=true;TrustServerCertificate=true";
            var dataDirectory = builder.Configuration["DataDirectory"];
            var jwt = JwtOptions.FromConfiguration(builder.Configuration);
            var cors = CorsOptions.FromConfiguration(builder.Configuration);

            builder.Services.AddSingleton<IHbSessionFactory>(_ => HbBootstrap.CreateSessionFactory(connectionString, dataDirectory));

            if (cors.IsEnabled)
            {
                builder.Services.AddCors(options =>
                {
                    options.AddPolicy(CorsOptions.PolicyName, policy =>
                    {
                        if (cors.AllowAnyOrigin)
                        {
                            policy.AllowAnyOrigin();
                        }
                        else
                        {
                            policy.WithOrigins(cors.AllowedOrigins.ToArray());
                        }

                        policy
                            .AllowAnyHeader()
                            .AllowAnyMethod()
                            .SetPreflightMaxAge(TimeSpan.FromMinutes(10));
                    });
                });
            }

            builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(options =>
                {
                    options.MapInboundClaims = false;
                    options.TokenValidationParameters = jwt.CreateValidationParameters();
                    options.Events = new JwtBearerEvents
                    {
                        OnTokenValidated = OnTokenValidatedAsync
                    };
                });
            builder.Services.AddAuthorization(options =>
            {
                options.AddPolicy("root", policy => policy.RequireRole("root"));
            });

            var app = builder.Build();

            app.Use(async (context, next) =>
            {
                var language = HbLocalization.ResolveTag(context.Request.Headers.AcceptLanguage.ToString());
                CultureInfo.CurrentUICulture = HbLocalization.CultureFor(HbLocalization.Parse(language));
                await next();
            });

            if (cors.IsEnabled)
            {
                app.UseCors(CorsOptions.PolicyName);
            }

            app.UseAuthentication();
            app.UseAuthorization();
            app.Use(async (context, next) =>
            {
                try
                {
                    await next();
                }
                catch (HbTablespaceHeaderException ex)
                {
                    await WriteErrorAsync(context, StatusCodes.Status400BadRequest, ex.Message);
                }
                catch (HbTablespaceAccessException ex)
                {
                    await WriteErrorAsync(context, StatusCodes.Status403Forbidden, ex.Message);
                }
            });

            app.MapGet("/api/health", () => Results.Ok(new { status = "ok", version = HbProductInfo.VersionShort }));

            app.MapPost("/api/auth/login", (IHbSessionFactory factory, LoginRequest request) =>
            {
                try
                {
                    var login = factory.Login(request.User, request.Password);
                    var userName = string.IsNullOrWhiteSpace(login.UserName) ? request.User : login.UserName;
                    var tokens = JwtTokenService.CreatePair(userName, login.Roles, login.SecurityStamp, jwt);
                    return Results.Ok(new
                    {
                        token = tokens.AccessToken,
                        refreshToken = tokens.RefreshToken,
                        roles = login.Roles,
                        tablespaces = login.Tablespaces
                    });
                }
                catch (HbException ex)
                {
                    return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status401Unauthorized);
                }
            });

            app.MapPost("/api/auth/refresh", async (IHbSessionFactory factory, RefreshRequest request) =>
            {
                var refreshPrincipal = JwtTokenService.ValidateRefreshToken(request.RefreshToken, jwt);
                var userName = refreshPrincipal?.FindFirstValue(JwtTokenService.SubClaim);
                if (refreshPrincipal is null || string.IsNullOrWhiteSpace(userName))
                {
                    return UnauthorizedRefresh();
                }

                try
                {
                    var auth = (IAuthenticationService)factory.GetSystemService(typeof(IAuthenticationService));
                    var fresh = await auth.ResolveAsync(userName);
                    var stamp = refreshPrincipal.FindFirstValue(JwtTokenService.SecurityStampClaim);
                    if (!JwtTokenService.StampsEqual(stamp, fresh.SecurityStamp))
                    {
                        return UnauthorizedRefresh();
                    }

                    var tokens = JwtTokenService.CreatePair(fresh.Name, fresh.Roles, fresh.SecurityStamp, jwt);
                    return Results.Ok(new { token = tokens.AccessToken, refreshToken = tokens.RefreshToken });
                }
                catch (HbException)
                {
                    return UnauthorizedRefresh();
                }
            });

            app.MapPost("/api/auth/change-password", async (IHbSessionFactory factory, HttpContext ctx, ChangePasswordRequest request) =>
            {
                try
                {
                    var user = ReadUser(ctx);
                    var auth = (IAuthenticationService)factory.GetSystemService(typeof(IAuthenticationService));
                    await auth.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
                    var fresh = await auth.ResolveAsync(user);
                    var tokens = JwtTokenService.CreatePair(fresh.Name, fresh.Roles, fresh.SecurityStamp, jwt);
                    return Results.Ok(new { token = tokens.AccessToken, refreshToken = tokens.RefreshToken });
                }
                catch (HbException ex)
                {
                    return Results.BadRequest(new { error = ex.Message });
                }
            }).RequireAuthorization();

            app.MapGet("/api/accounts", async (IHbSessionFactory factory, HttpContext ctx) =>
            {
                try
                {
                    var identity = ReadIdentity(ctx);
                    using var session = factory.OpenTrusted(identity.User, identity.Tablespace);
                    var accounts = await session.GetService<IAccountsService>().GetAccountsAsync();
                    return Results.Ok(accounts);
                }
                catch (HbException ex) when (ex is not HbTablespaceAccessException)
                {
                    return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status401Unauthorized);
                }
            }).RequireAuthorization();

            app.MapGet("/api/accounts/{id:int}", async (IHbSessionFactory factory, HttpContext ctx, int id) =>
            {
                try
                {
                    var identity = ReadIdentity(ctx);
                    using var session = factory.OpenTrusted(identity.User, identity.Tablespace);
                    var account = await session.GetService<IAccountsService>().GetAccountAsync(id);
                    return account is null ? Results.NotFound() : Results.Ok(account);
                }
                catch (HbException ex) when (ex is not HbTablespaceAccessException)
                {
                    return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status401Unauthorized);
                }
            }).RequireAuthorization();

            app.MapPost("/api/accounts", async (IHbSessionFactory factory, HttpContext ctx, Account account) =>
            {
                try
                {
                    var identity = ReadIdentity(ctx);
                    using var session = factory.OpenTrusted(identity.User, identity.Tablespace);
                    int newId = await session.GetService<IAccountsService>().AddAccountAsync(account);
                    return Results.Ok(newId);
                }
                catch (HbException ex) when (ex is not HbTablespaceAccessException)
                {
                    return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status401Unauthorized);
                }
            }).RequireAuthorization();

            app.MapPut("/api/accounts/{id:int}", async (IHbSessionFactory factory, HttpContext ctx, int id, Account account) =>
            {
                try
                {
                    var identity = ReadIdentity(ctx);
                    using var session = factory.OpenTrusted(identity.User, identity.Tablespace);
                    account.Id = id;
                    await session.GetService<IAccountsService>().UpdateAccountAsync(account);
                    return Results.Ok(id);
                }
                catch (HbException ex) when (ex is not HbTablespaceAccessException)
                {
                    return Results.BadRequest(new { error = ex.Message });
                }
            }).RequireAuthorization();

            app.MapDelete("/api/accounts/{id:int}", async (IHbSessionFactory factory, HttpContext ctx, int id) =>
            {
                try
                {
                    var identity = ReadIdentity(ctx);
                    using var session = factory.OpenTrusted(identity.User, identity.Tablespace);
                    await session.GetService<IAccountsService>().DeleteAccountAsync(id);
                    return Results.Ok();
                }
                catch (HbException ex) when (ex is not HbTablespaceAccessException)
                {
                    return Results.BadRequest(new { error = ex.Message });
                }
            }).RequireAuthorization();

            app.MapPost("/api/accounts/{id:int}/merge", async (IHbSessionFactory factory, HttpContext ctx, int id, MergeExpenseArticleRequest request) =>
            {
                try
                {
                    var identity = ReadIdentity(ctx);
                    using var session = factory.OpenTrusted(identity.User, identity.Tablespace);
                    var updated = await session.GetService<IAccountsService>().MergeExpenseArticlesAsync(id, request.DestinationId);
                    return Results.Ok(updated);
                }
                catch (HbException ex) when (ex is not HbTablespaceAccessException)
                {
                    return Results.BadRequest(new { error = ex.Message });
                }
            }).RequireAuthorization();

            app.MapPost("/api/accounts/{id:int}/move", async (IHbSessionFactory factory, HttpContext ctx, int id, MoveExpenseArticleRequest request) =>
            {
                try
                {
                    var identity = ReadIdentity(ctx);
                    using var session = factory.OpenTrusted(identity.User, identity.Tablespace);
                    await session.GetService<IAccountsService>().MoveExpenseArticleAsync(id, request.GroupId);
                    return Results.Ok(id);
                }
                catch (HbException ex) when (ex is not HbTablespaceAccessException)
                {
                    return Results.BadRequest(new { error = ex.Message });
                }
            }).RequireAuthorization();

            app.MapGet("/api/transactions", async (IHbSessionFactory factory, HttpContext ctx) =>
            {
                try
                {
                    var identity = ReadIdentity(ctx);
                    using var session = factory.OpenTrusted(identity.User, identity.Tablespace);
                    var transactions = await session.GetService<ITransactionsService>().GetTransactionsAsync();
                    return Results.Ok(transactions.Select(t => new
                    {
                        t.Id,
                        t.Date,
                        t.DebitAccountId,
                        t.CreditAccountId,
                        t.Amount,
                        t.Quantity,
                        amountText = t.Amount.ToString("0.####", CultureInfo.InvariantCulture),
                        quantityText = t.Quantity.ToString("0.####", CultureInfo.InvariantCulture),
                        t.Comment,
                        t.OperationKind,
                        t.CounterpartyName
                    }));
                }
                catch (HbException ex) when (ex is not HbTablespaceAccessException)
                {
                    return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status401Unauthorized);
                }
            }).RequireAuthorization();

            app.MapPost("/api/transactions", async (IHbSessionFactory factory, HttpContext ctx, Transaction transaction) =>
            {
                try
                {
                    var identity = ReadIdentity(ctx);
                    using var session = factory.OpenTrusted(identity.User, identity.Tablespace);
                    long newId = await session.GetService<ITransactionsService>().AddTransactionAsync(transaction);
                    return Results.Ok(newId);
                }
                catch (HbException ex) when (ex is not HbTablespaceAccessException)
                {
                    return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status401Unauthorized);
                }
            }).RequireAuthorization();

            app.MapPut("/api/transactions/{id:long}", async (IHbSessionFactory factory, HttpContext ctx, long id, Transaction transaction) =>
            {
                try
                {
                    var identity = ReadIdentity(ctx);
                    using var session = factory.OpenTrusted(identity.User, identity.Tablespace);
                    transaction.Id = id;
                    await session.GetService<ITransactionsService>().UpdateTransactionAsync(transaction);
                    return Results.Ok(id);
                }
                catch (HbException ex) when (ex is not HbTablespaceAccessException)
                {
                    return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status401Unauthorized);
                }
            }).RequireAuthorization();

            app.MapDelete("/api/transactions/{id:long}", async (IHbSessionFactory factory, HttpContext ctx, long id) =>
            {
                try
                {
                    var identity = ReadIdentity(ctx);
                    using var session = factory.OpenTrusted(identity.User, identity.Tablespace);
                    await session.GetService<ITransactionsService>().DeleteTransactionAsync(id);
                    return Results.Ok();
                }
                catch (HbException ex) when (ex is not HbTablespaceAccessException)
                {
                    return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status401Unauthorized);
                }
            }).RequireAuthorization();

            app.MapGet("/api/report", (IHbSessionFactory factory, HttpContext ctx, string? path, DateTimeOffset? start, DateTimeOffset? end) =>
            {
                try
                {
                    var identity = ReadIdentity(ctx);
                    using var session = factory.OpenTrusted(identity.User, identity.Tablespace);
                    var startDate = start?.Date;
                    var endDate = end?.Date;
                    if (startDate > endDate) return Results.BadRequest();
                    using var reporter = session.GetService<IHbReportProvider>().GetReporter(startDate, endDate);
                    var nodes = reporter.GetReportNodes(path);
                    return Results.Ok(nodes);
                }
                catch (HbException ex) when (ex is not HbTablespaceAccessException)
                {
                    return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status401Unauthorized);
                }
            }).RequireAuthorization();

            app.MapGet("/api/olap", (IHbSessionFactory factory, HttpContext ctx, int? level, DateTimeOffset? start, DateTimeOffset? end, bool? catalog, string? name, string? code, bool? export) =>
            {
                try
                {
                    var identity = ReadIdentity(ctx);
                    using var session = factory.OpenTrusted(identity.User, identity.Tablespace);
                    var provider = session.GetService<IHbOlapReportProvider>();
                    var detail = (HbOlapDetailLevel)(level ?? (int)HbOlapDetailLevel.Month);
                    var startDate = start?.Date;
                    var endDate = end?.Date;
                    if (!Enum.IsDefined(detail) || startDate > endDate) return Results.BadRequest();
                    var reports = provider.GetOlapReports(detail, startDate, endDate);
                    try
                    {
                        if (catalog == true) return Results.Ok(reports.Select(DescribeOlapReport).ToArray());
                        IHbOlapReport? report;
                        if (code != null)
                            report = reports.FirstOrDefault(r => string.Equals(r.Code, code, StringComparison.OrdinalIgnoreCase));
                        else if (name == null)
                            report = reports.FirstOrDefault();
                        else
                            report = reports.FirstOrDefault(r => r.DimensionName == name || string.Equals(r.Code, name, StringComparison.OrdinalIgnoreCase));
                        if (report == null) return Results.NotFound();
                        if (export == true) return Results.Ok(report.GetExportData());
                        var dto = DescribeOlapReport(report);
                        dto.Rows = report.GetData().ToList();
                        return Results.Ok(dto);
                    }
                    finally
                    {
                        foreach (var report in reports) report.Dispose();
                    }
                }
                catch (HbException ex) when (ex is not HbTablespaceAccessException)
                {
                    return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status401Unauthorized);
                }
            }).RequireAuthorization();

            app.MapGet("/api/balances", async (IHbSessionFactory factory, HttpContext ctx) =>
            {
                try
                {
                    var identity = ReadIdentity(ctx);
                    using var session = factory.OpenTrusted(identity.User, identity.Tablespace);
                    var svc = session.GetService<ICurrencyBalanceService>();
                    return Results.Ok(await svc.GetBalancesAsync(DateTime.Today));
                }
                catch (HbException ex) when (ex is not HbTablespaceAccessException)
                {
                    return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status401Unauthorized);
                }
            }).RequireAuthorization();

            app.MapGet("/api/base-currency", async (IHbSessionFactory factory, HttpContext ctx) =>
            {
                try
                {
                    var identity = ReadIdentity(ctx);
                    using var session = factory.OpenTrusted(identity.User, identity.Tablespace);
                    var svc = session.GetService<IBaseCurrencyService>();
                    return Results.Ok(new { currency = await svc.GetActiveBaseCurrencyAsync() });
                }
                catch (HbException ex) when (ex is not HbTablespaceAccessException)
                {
                    return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status401Unauthorized);
                }
            }).RequireAuthorization();

            MapCurrencyEndpoints(app);
            MapAdminEndpoints(app);

            return app;
        }

        private static void MapCurrencyEndpoints(WebApplication app)
        {
            app.MapGet("/api/currency/providers", (IHbSessionFactory factory) =>
            {
                var catalog = (ICurrencyProviderCatalog)factory.GetSystemService(typeof(ICurrencyProviderCatalog));
                return Results.Ok(catalog.Providers.Select(p => new { name = p.Name }).ToArray());
            }).RequireAuthorization();

            app.MapGet("/api/currency/providers/{name}/currencies", async (IHbSessionFactory factory, string name) =>
            {
                var provider = FindCurrencyProvider(factory, name);
                if (provider is null)
                {
                    return Results.NotFound();
                }

                try
                {
                    return Results.Ok(await provider.GetCurrenciesAsync());
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status502BadGateway);
                }
            }).RequireAuthorization();

            app.MapGet("/api/currency/providers/{name}/rates", async (IHbSessionFactory factory, string name, DateTime? date) =>
            {
                var provider = FindCurrencyProvider(factory, name);
                if (provider is null)
                {
                    return Results.NotFound();
                }

                try
                {
                    return Results.Ok(await provider.GetRatesAsync(date?.Date ?? DateTime.Today));
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status502BadGateway);
                }
            }).RequireAuthorization();

            app.MapGet("/api/currency/settings", (IHbSessionFactory factory) =>
            {
                var settings = GetCurrencySettings(factory).Load();
                return Results.Ok(settings);
            }).RequireAuthorization();

            app.MapPut("/api/currency/settings", (IHbSessionFactory factory, CurrencySettings settings) =>
            {
                GetCurrencySettings(factory).Save(settings);
                return Results.Ok();
            }).RequireAuthorization();
        }

        private static ICurrencyRatesProvider? FindCurrencyProvider(IHbSessionFactory factory, string name)
        {
            var catalog = (ICurrencyProviderCatalog)factory.GetSystemService(typeof(ICurrencyProviderCatalog));
            return catalog.Providers.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        private static ICurrencySettingsService GetCurrencySettings(IHbSessionFactory factory)
        {
            return (ICurrencySettingsService)factory.GetSystemService(typeof(ICurrencySettingsService));
        }

        private static async Task OnTokenValidatedAsync(TokenValidatedContext context)
        {
            var principal = context.Principal;
            var userName = principal?.FindFirstValue(JwtTokenService.SubClaim);
            var tokenType = principal?.FindFirstValue(JwtTokenService.TokenTypeClaim);
            if (!string.Equals(tokenType, JwtTokenService.AccessTokenType, StringComparison.Ordinal)
                || string.IsNullOrWhiteSpace(userName))
            {
                context.Fail(HbText.Get(HbKeys.Errors.Server.InvalidToken));
                return;
            }

            try
            {
                var factory = context.HttpContext.RequestServices.GetRequiredService<IHbSessionFactory>();
                var auth = (IAuthenticationService)factory.GetSystemService(typeof(IAuthenticationService));
                var fresh = await auth.ResolveAsync(userName);
                var stamp = principal!.FindFirstValue(JwtTokenService.SecurityStampClaim);
                if (!JwtTokenService.StampsEqual(stamp, fresh.SecurityStamp))
                {
                    context.Fail(HbText.Get(HbKeys.Errors.Server.SessionStale));
                    return;
                }

                var identity = new ClaimsIdentity(
                    JwtBearerDefaults.AuthenticationScheme,
                    JwtTokenService.SubClaim,
                    JwtTokenService.RoleClaim);
                identity.AddClaim(new Claim(JwtTokenService.SubClaim, fresh.Name));
                foreach (var role in fresh.Roles)
                {
                    identity.AddClaim(new Claim(JwtTokenService.RoleClaim, role));
                }

                context.Principal = new ClaimsPrincipal(identity);
            }
            catch (HbException)
            {
                context.Fail(HbText.Get(HbKeys.Errors.Auth.UserNotFound));
            }
        }

        private static async Task WriteErrorAsync(HttpContext context, int statusCode, string message)
        {
            if (context.Response.HasStarted)
            {
                return;
            }

            context.Response.StatusCode = statusCode;
            await context.Response.WriteAsJsonAsync(new { error = message });
        }

        private static IResult UnauthorizedRefresh()
        {
            return Results.Json(
                new { error = HbText.Get(HbKeys.Errors.Server.SessionExpired) },
                statusCode: StatusCodes.Status401Unauthorized);
        }

        private static OlapResultDto DescribeOlapReport(IHbOlapReport report) => new()
        {
            Code = report.Code,
            DimensionName = report.DimensionName,
            DetailLevel = report.DetailLevel,
            RowFields = report.RowFields,
            ColumnFields = report.ColumnFields,
            PageFields = report.PageFields,
            DataField = report.DataField,
            ConsolidationFunction = report.ConsolidationFunction
        };

        private static void MapAdminEndpoints(WebApplication app)
        {
            var adminGroup = app.MapGroup("/api/admin").RequireAuthorization("root");

            adminGroup.MapGet("/users", async (IHbSessionFactory factory) =>
            {
                var admin = GetAdmin(factory);
                return Results.Ok(await admin.GetUsersAsync());
            });

            adminGroup.MapGet("/groups", async (IHbSessionFactory factory) =>
            {
                var admin = GetAdmin(factory);
                return Results.Ok(await admin.GetGroupsAsync());
            });

            adminGroup.MapGet("/memberships", async (IHbSessionFactory factory) =>
            {
                var admin = GetAdmin(factory);
                return Results.Ok(await admin.GetMembershipsAsync());
            });

            adminGroup.MapPost("/memberships", async (IHbSessionFactory factory, AddMembershipRequest request) =>
            {
                try
                {
                    var admin = GetAdmin(factory);
                    return Results.Ok(await admin.AddMembershipAsync(request.GroupId, request.SubjectId));
                }
                catch (HbException ex)
                {
                    return Results.BadRequest(new { error = ex.Message });
                }
            });

            adminGroup.MapDelete("/memberships/{id:int}", async (IHbSessionFactory factory, int id) =>
            {
                var admin = GetAdmin(factory);
                await admin.RemoveMembershipAsync(id);
                return Results.Ok();
            });

            adminGroup.MapGet("/tablespaces", async (IHbSessionFactory factory) =>
            {
                var admin = GetAdmin(factory);
                return Results.Ok(await admin.GetTablespacesAsync());
            });

            adminGroup.MapGet("/acl", async (IHbSessionFactory factory) =>
            {
                var admin = GetAdmin(factory);
                return Results.Ok(await admin.GetAclAsync());
            });

            adminGroup.MapPost("/acl", async (IHbSessionFactory factory, GrantAclRequest request) =>
            {
                try
                {
                    var admin = GetAdmin(factory);
                    return Results.Ok(await admin.GrantAclAsync(request.SubjectId, request.ObjectId, request.Permissions));
                }
                catch (HbException ex)
                {
                    return Results.BadRequest(new { error = ex.Message });
                }
            });

            adminGroup.MapDelete("/acl/{id:int}", async (IHbSessionFactory factory, int id) =>
            {
                var admin = GetAdmin(factory);
                await admin.RevokeAclAsync(id);
                return Results.Ok();
            });

            adminGroup.MapPost("/users", async (IHbSessionFactory factory, CreateUserRequest request) =>
            {
                var admin = GetAdmin(factory);
                return Results.Ok(await admin.CreateUserAsync(request.Name, request.Password));
            });

            adminGroup.MapPost("/groups", async (IHbSessionFactory factory, CreateGroupRequest request) =>
            {
                var admin = GetAdmin(factory);
                return Results.Ok(await admin.CreateGroupAsync(request.Name));
            });

            adminGroup.MapDelete("/subjects/{id:int}", async (IHbSessionFactory factory, int id) =>
            {
                var admin = GetAdmin(factory);
                await admin.RemoveSubjectAsync(id);
                return Results.Ok();
            });

            adminGroup.MapPost("/subjects/{id:int}/password", async (IHbSessionFactory factory, int id, ResetPasswordRequest request) =>
            {
                var admin = GetAdmin(factory);
                await admin.ResetPasswordAsync(id, request.Password);
                return Results.Ok();
            });

            adminGroup.MapPost("/tablespaces", async (IHbSessionFactory factory, CreateTablespaceRequest request) =>
            {
                var admin = GetAdmin(factory);
                return Results.Ok(await admin.CreateTablespaceAsync(request.Name));
            });

            adminGroup.MapDelete("/tablespaces/{id:int}", async (IHbSessionFactory factory, int id) =>
            {
                try
                {
                    var admin = GetAdmin(factory);
                    await admin.DeleteTablespaceAsync(id);
                    return Results.Ok();
                }
                catch (HbException ex)
                {
                    return Results.BadRequest(new { error = ex.Message });
                }
            });

            adminGroup.MapPost("/backup", (BackupOptions options, IConfiguration configuration, ManualBackupRunner runner, ILogger<ManualBackupRunner> logger) =>
            {
                if (!options.IsConfigured)
                {
                    return Results.BadRequest(new { error = "Резервное копирование не настроено (Backup:Directory)." });
                }

                BackupRequest request;
                try
                {
                    request = ServerBackup.CreateRequest(configuration, options);
                }
                catch (Exception ex)
                {
                    return Results.BadRequest(new { error = ex.Message });
                }

                if (!runner.TryStart(request, logger))
                {
                    return Results.Conflict(new { error = "Резервное копирование уже выполняется." });
                }

                return Results.Accepted("/api/admin/backup", new { status = "started" });
            });

            adminGroup.MapGet("/backup", (ManualBackupRunner runner) => Results.Ok(runner.GetStatus()));

            adminGroup.MapGet("/backups", (BackupOptions options) =>
            {
                if (!options.IsConfigured)
                {
                    return Results.Ok(Array.Empty<object>());
                }

                var directory = options.ResolveDirectory();
                if (!Directory.Exists(directory))
                {
                    return Results.Ok(Array.Empty<object>());
                }

                var prefix = BackupPaths.ArchivePrefix(BackupPaths.ScopeService);
                var items = Directory.EnumerateFiles(directory, prefix + "*.zip", SearchOption.TopDirectoryOnly)
                    .Select(path => new FileInfo(path))
                    .OrderByDescending(file => file.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(file => new
                    {
                        name = file.Name,
                        sizeBytes = file.Length,
                        modifiedUtc = new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero)
                    })
                    .ToArray();
                return Results.Ok(items);
            });
        }

        private static IHbAdminService GetAdmin(IHbSessionFactory factory)
        {
            return (IHbAdminService)factory.GetSystemService(typeof(IHbAdminService))
                ?? throw new InvalidOperationException("IHbAdminService is not registered.");
        }

        private static (string User, string Tablespace) ReadIdentity(HttpContext ctx)
        {
            var values = ctx.Request.Headers["X-Hb-Tablespace"];
            if (values.Count != 1 || string.IsNullOrWhiteSpace(values[0]))
            {
                throw new HbTablespaceHeaderException(HbText.Get(HbKeys.Errors.Server.TablespaceHeaderMissing));
            }

            return (ReadUser(ctx), values[0]!.Trim());
        }

        private static string ReadUser(HttpContext ctx)
        {
            return ctx.User.FindFirstValue(JwtTokenService.SubClaim) ?? string.Empty;
        }
    }
}
