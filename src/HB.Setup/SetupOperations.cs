using System.Diagnostics;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using HB.Bootstrap;
using HB.Infrastructure.Data.Migration;
using Microsoft.Data.SqlClient;

namespace HB.Setup
{
    public sealed class InitOptions
    {
        public string Instance { get; set; } = "MSSQLLocalDB";
        public string DataDir { get; set; } = string.Empty;
        public string DataRoot { get; set; } = string.Empty;
        public string SystemDb { get; set; } = "HB_Primary_System";
        public string TenantDb { get; set; } = "HB_Primary_Work";
        public string Tablespace { get; set; } = "primary";
        public string AdminUser { get; set; } = "admin";
        public string AdminPassword { get; set; } = string.Empty;
    }

    public sealed class CleanupOptions
    {
        public string Instance { get; set; } = "HomeBuhServer";
        public string DataDir { get; set; } = string.Empty;
    }

    public static class LocalDb
    {
        public const string Prefix = @"(localdb)\";

        public static string NormalizeInstance(string value)
        {
            var trimmed = (value ?? string.Empty).Trim();
            if (trimmed.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed[Prefix.Length..].Trim();
            }

            if (trimmed.Length == 0)
            {
                throw new ArgumentException("Имя экземпляра LocalDB не задано.");
            }

            return trimmed;
        }

        public static string MasterConnectionString(string instance)
            => $"Server={Prefix}{NormalizeInstance(instance)};Integrated Security=true;TrustServerCertificate=true";

        public static string DatabaseConnectionString(string instance, string database)
            => $"Server={Prefix}{NormalizeInstance(instance)};Database={database};Integrated Security=true;TrustServerCertificate=true";

        public static void EnsureStarted(string instance)
        {
            instance = NormalizeInstance(instance);
            if (!InstanceExists(instance))
            {
                var created = RunSqlLocalDb($"create \"{Escape(instance)}\" -s");
                if (!InstanceExists(instance))
                {
                    throw new InvalidOperationException($"Не удалось создать экземпляр LocalDB «{instance}»: {created.Output}".Trim());
                }
            }

            var started = RunSqlLocalDb($"start \"{Escape(instance)}\"");
            if (!started.Success && !started.Output.Contains("already", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Не удалось запустить экземпляр LocalDB «{instance}»: {started.Output}".Trim());
            }
        }

        public static bool InstanceExists(string instance)
        {
            var normalized = NormalizeInstance(instance);
            var result = RunSqlLocalDb("info");
            if (!result.Success)
            {
                return false;
            }

            return result.Output
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Any(line => string.Equals(line.Trim(), normalized, StringComparison.OrdinalIgnoreCase));
        }

        public static void StopAndDelete(string instance)
        {
            instance = NormalizeInstance(instance);
            RunSqlLocalDb($"stop \"{Escape(instance)}\" -k");
            RunSqlLocalDb($"delete \"{Escape(instance)}\"");
        }

        public static bool TableExists(string masterConnectionString, string database, string table)
        {
            try
            {
                using var connection = new SqlConnection(masterConnectionString);
                connection.Open();
                using var command = new SqlCommand(
                    "SELECT CASE WHEN DB_ID(@db) IS NULL THEN 0 WHEN OBJECT_ID(QUOTENAME(@db) + N'.dbo.' + QUOTENAME(@table), N'U') IS NOT NULL THEN 1 ELSE 0 END",
                    connection);
                command.Parameters.AddWithValue("@db", database);
                command.Parameters.AddWithValue("@table", table);
                var result = command.ExecuteScalar();
                return result is not null && result != DBNull.Value && Convert.ToInt32(result) == 1;
            }
            catch (SqlException)
            {
                return false;
            }
        }

        private static (bool Success, string Output) RunSqlLocalDb(string arguments)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "sqllocaldb",
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Не удалось запустить sqllocaldb.");
            var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
            if (!process.WaitForExit(30000))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                }

                return (false, "sqllocaldb не завершился за 30 с.");
            }

            return (process.ExitCode == 0, output);
        }

        private static string Escape(string value) => value.Replace("\"", string.Empty);
    }

    public static class SetupOperations
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        public static int Init(InitOptions options)
        {
            if (!string.IsNullOrWhiteSpace(options.DataRoot))
            {
                options.DataDir = Path.Combine(options.DataRoot.Trim(), "Users", CurrentUserSid());
            }

            if (string.IsNullOrWhiteSpace(options.DataDir))
            {
                throw new InvalidOperationException("Каталог данных не задан (--data-dir или --data-root).");
            }

            Directory.CreateDirectory(options.DataDir);
            LocalDb.EnsureStarted(options.Instance);
            var master = LocalDb.MasterConnectionString(options.Instance);
            var systemData = Path.Combine(options.DataDir, options.SystemDb + ".mdf");
            var systemLog = Path.Combine(options.DataDir, options.SystemDb + "_log.ldf");
            var system = new SystemDbInitializer(master, options.SystemDb, systemData, systemLog);

            var systemInitialized = LocalDb.TableExists(master, options.SystemDb, "Subjects");
            var hasPassword = !string.IsNullOrWhiteSpace(options.AdminPassword);
            if (!systemInitialized)
            {
                if (!hasPassword)
                {
                    throw new InvalidOperationException("Пароль администратора не задан (--password).");
                }

                system.Initialize();
            }

            if (hasPassword)
            {
                system.SeedAdmin(options.AdminUser, options.AdminPassword);
            }

            var tenantData = Path.Combine(options.DataDir, options.TenantDb + ".mdf");
            var tenantLog = Path.Combine(options.DataDir, options.TenantDb + "_log.ldf");
            if (!LocalDb.TableExists(master, options.TenantDb, "Accounts"))
            {
                new DbMigrator(master, options.TenantDb, tenantData, tenantLog).Migrate();
            }

            system.SeedTablespace(options.Tablespace, LocalDb.DatabaseConnectionString(options.Instance, options.TenantDb));
            Console.WriteLine($"INIT OK: instance={LocalDb.NormalizeInstance(options.Instance)}, system={options.SystemDb}, tenant={options.TenantDb}, tablespace={options.Tablespace}, data={options.DataDir}");
            return 0;
        }

        public static int Verify(InitOptions options)
        {
            var instance = LocalDb.NormalizeInstance(options.Instance);
            if (!LocalDb.InstanceExists(instance))
            {
                Console.Error.WriteLine($"VERIFY FAIL: экземпляр LocalDB «{instance}» не найден.");
                return 1;
            }

            var master = LocalDb.MasterConnectionString(instance);
            if (!LocalDb.TableExists(master, options.SystemDb, "Subjects"))
            {
                Console.Error.WriteLine($"VERIFY FAIL: системная БД «{options.SystemDb}» не инициализирована.");
                return 1;
            }

            if (!LocalDb.TableExists(master, options.TenantDb, "Accounts"))
            {
                Console.Error.WriteLine($"VERIFY FAIL: БД табличного пространства «{options.TenantDb}» не инициализирована.");
                return 1;
            }

            if (!string.IsNullOrWhiteSpace(options.AdminPassword))
            {
                using var factory = HbBootstrap.CreateSessionFactory(LocalDb.DatabaseConnectionString(instance, options.SystemDb));
                var login = factory.Login(options.AdminUser, options.AdminPassword);
                Console.WriteLine($"VERIFY OK: instance={instance}, admin={login.UserName}, tablespaces={login.Tablespaces.Count}");
            }
            else
            {
                Console.WriteLine($"VERIFY OK: instance={instance}, system={options.SystemDb}, tenant={options.TenantDb}");
            }

            return 0;
        }

        public static int InitTablespace(InitOptions options, string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new InvalidOperationException("Имя табличного пространства не задано (--name).");
            }

            var dataDir = string.IsNullOrWhiteSpace(options.DataDir) ? throw new InvalidOperationException("Каталог данных не задан (--data-dir).") : options.DataDir;
            Directory.CreateDirectory(dataDir);
            LocalDb.EnsureStarted(options.Instance);
            var instance = LocalDb.NormalizeInstance(options.Instance);
            var master = LocalDb.MasterConnectionString(instance);
            var catalog = "HB_" + Sanitize(name);
            if (!LocalDb.TableExists(master, catalog, "Accounts"))
            {
                new DbMigrator(master, catalog, Path.Combine(dataDir, catalog + ".mdf"), Path.Combine(dataDir, catalog + "_log.ldf")).Migrate();
            }

            new SystemDbInitializer(master, options.SystemDb, Path.Combine(dataDir, options.SystemDb + ".mdf"), Path.Combine(dataDir, options.SystemDb + "_log.ldf"))
                .SeedTablespace(name, LocalDb.DatabaseConnectionString(instance, catalog));
            Console.WriteLine($"INIT TABLESPACE OK: name={name}, database={catalog}, instance={instance}");
            return 0;
        }

        public static int Cleanup(CleanupOptions options)
        {
            var instance = LocalDb.NormalizeInstance(options.Instance);
            if (string.Equals(instance, "MSSQLLocalDB", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Общий пользовательский экземпляр MSSQLLocalDB не удаляется.");
            }

            if (LocalDb.InstanceExists(instance))
            {
                try
                {
                    DropHomeBuhDatabases(LocalDb.MasterConnectionString(instance));
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("Cleanup databases warning: " + ex.Message);
                }

                LocalDb.StopAndDelete(instance);
            }

            if (!string.IsNullOrWhiteSpace(options.DataDir) && Directory.Exists(options.DataDir))
            {
                foreach (var file in Directory.EnumerateFiles(options.DataDir, "*", SearchOption.AllDirectories))
                {
                    var extension = Path.GetExtension(file);
                    if (string.Equals(extension, ".mdf", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(extension, ".ldf", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(extension, ".ndf", StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            File.Delete(file);
                        }
                        catch (Exception ex)
                        {
                            Console.Error.WriteLine($"Cleanup file warning: {file}: {ex.Message}");
                        }
                    }
                }
            }

            Console.WriteLine($"CLEANUP OK: instance={instance}, data={options.DataDir}");
            return 0;
        }

        public static int Prepare(string dataRoot, string? userSid, string? logsDir)
        {
            if (string.IsNullOrWhiteSpace(dataRoot))
            {
                throw new InvalidOperationException("Корень данных не задан (--data-dir).");
            }

            userSid = string.IsNullOrWhiteSpace(userSid) ? CurrentUserSid() : userSid!.Trim();
            var serviceDir = Path.Combine(dataRoot, "Service");
            var usersDir = Path.Combine(dataRoot, "Users");
            var logs = string.IsNullOrWhiteSpace(logsDir)
                ? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dataRoot).TrimEnd(Path.DirectorySeparatorChar)) ?? dataRoot, "logs")
                : logsDir!;

            Directory.CreateDirectory(dataRoot);
            Directory.CreateDirectory(serviceDir);
            Directory.CreateDirectory(usersDir);
            Directory.CreateDirectory(logs);

            RunIcacls(dataRoot, "/inheritance:r");
            Grant(dataRoot, "*S-1-5-32-544:(OI)(CI)F", "*S-1-5-18:(OI)(CI)F", "*S-1-5-32-545:(X)");

            RunIcacls(serviceDir, "/inheritance:r");
            Grant(serviceDir, "*S-1-5-32-544:(OI)(CI)F", "*S-1-5-18:(OI)(CI)F", "*S-1-5-20:(OI)(CI)M");

            RunIcacls(usersDir, "/inheritance:r");
            Grant(usersDir, "*S-1-5-32-544:(OI)(CI)F", "*S-1-5-18:(OI)(CI)F", "*S-1-3-0:(OI)(CI)F", "*S-1-5-32-545:(X,AD)");

            RunIcacls(logs, "/inheritance:r");
            Grant(logs, "*S-1-5-32-544:(OI)(CI)F", "*S-1-5-18:(OI)(CI)F", "*S-1-5-20:(OI)(CI)M");

            if (!string.IsNullOrWhiteSpace(userSid))
            {
                var userDir = Path.Combine(usersDir, userSid!.Trim());
                Directory.CreateDirectory(userDir);
                Grant(userDir, "*" + userSid.Trim() + ":(OI)(CI)F");
            }

            Console.WriteLine($"PREPARE OK: data={dataRoot}, service={serviceDir}, users={usersDir}, logs={logs}");
            return 0;
        }

        public static int Configure(
            string dataRoot,
            string transport,
            string serverHost,
            int serverPort,
            int webPort,
            bool includeServer,
            bool includeWeb,
            string installationJsonPath,
            string? serverConfigPath,
            string? webDir,
            string? userSid,
            bool preserveExisting = false)
        {
            if (string.IsNullOrWhiteSpace(dataRoot))
            {
                throw new InvalidOperationException("Корень данных не задан (--data-dir).");
            }

            if (string.IsNullOrWhiteSpace(installationJsonPath))
            {
                throw new InvalidOperationException("Путь installation.json не задан (--installation-json).");
            }

            userSid = string.IsNullOrWhiteSpace(userSid) ? null : userSid!.Trim();
            var host = string.IsNullOrWhiteSpace(serverHost) ? "localhost" : serverHost.Trim();
            var normalizedTransport = NormalizeTransport(transport);
            if (normalizedTransport is null)
            {
                throw new InvalidOperationException("Транспорт должен быть inproc или http.");
            }

            transport = normalizedTransport;

            if (serverPort is < 1 or > 65535)
            {
                throw new InvalidOperationException("Порт сервера должен быть в диапазоне 1..65535.");
            }

            if (webPort is < 1 or > 65535)
            {
                throw new InvalidOperationException("Порт Web UI должен быть в диапазоне 1..65535.");
            }

            var data = Path.GetFullPath(dataRoot);
            var serviceDir = Path.Combine(data, "Service");
            var usersDir = Path.Combine(data, "Users");
            var logsDir = Path.Combine(Path.GetDirectoryName(data.TrimEnd(Path.DirectorySeparatorChar)) ?? data, "logs");

            JsonObject? existingDatabase = null;
            string? existingServerUrl = null;
            string? existingWebOrigin = null;
            if (preserveExisting && File.Exists(installationJsonPath))
            {
                try
                {
                    if (JsonNode.Parse(File.ReadAllText(installationJsonPath)) is JsonObject existing)
                    {
                        var existingTransport = NormalizeTransport(existing["transport"]?.GetValue<string>());
                        if (existingTransport is not null)
                        {
                            transport = existingTransport;
                        }

                        var existingHost = existing["server"]?["host"]?.GetValue<string>();
                        if (!string.IsNullOrWhiteSpace(existingHost))
                        {
                            host = existingHost!.Trim();
                        }

                        var existingPort = TryGetInt(existing["server"]?["port"]);
                        if (existingPort is >= 1 and <= 65535)
                        {
                            serverPort = existingPort.Value;
                        }

                        var existingWebPort = TryGetInt(existing["web"]?["port"]);
                        if (existingWebPort is >= 1 and <= 65535)
                        {
                            webPort = existingWebPort.Value;
                        }

                        existingServerUrl = existing["server"]?["url"]?.GetValue<string>();
                        existingWebOrigin = existing["web"]?["origin"]?.GetValue<string>();
                        existingDatabase = existing["database"]?.DeepClone() as JsonObject;
                    }
                }
                catch
                {
                }
            }

            var installation = new JsonObject
            {
                ["transport"] = transport,
                ["server"] = new JsonObject
                {
                    ["host"] = host,
                    ["port"] = serverPort,
                    ["url"] = string.IsNullOrWhiteSpace(existingServerUrl) ? $"http://{host}:{serverPort}" : existingServerUrl!.Trim()
                },
                ["database"] = existingDatabase ?? new JsonObject
                {
                    ["instance"] = @"(localdb)\MSSQLLocalDB",
                    ["master"] = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true",
                    ["systemDatabase"] = "HB_Primary_System",
                    ["tenantDatabase"] = "HB_Primary_Work",
                    ["tablespace"] = "primary",
                    ["dataDirectory"] = usersDir
                },
                ["web"] = new JsonObject
                {
                    ["port"] = webPort,
                    ["origin"] = string.IsNullOrWhiteSpace(existingWebOrigin) ? $"http://{host}:{webPort}" : existingWebOrigin!.Trim()
                }
            };
            WriteJson(installationJsonPath, installation);

            if (includeServer && !string.IsNullOrWhiteSpace(serverConfigPath))
            {
                JsonObject? existing = null;
                if (File.Exists(serverConfigPath))
                {
                    try
                    {
                        existing = JsonNode.Parse(File.ReadAllText(serverConfigPath)) as JsonObject;
                    }
                    catch
                    {
                        existing = null;
                    }
                }

                var jwt = existing?["Jwt"]?.DeepClone() as JsonObject ?? new JsonObject();
                if (string.IsNullOrWhiteSpace(jwt["Key"]?.GetValue<string>()))
                {
                    jwt["Key"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
                }

                jwt["AccessTokenLifetime"] ??= "00:15:00";
                jwt["RefreshTokenLifetime"] ??= "7.00:00:00";
                jwt["ClockSkew"] ??= "00:00:30";

                var origins = new JsonArray();
                if (existing?["Cors"]?["AllowedOrigins"] is JsonArray previous)
                {
                    foreach (var item in previous)
                    {
                        var value = item?.GetValue<string>();
                        if (!string.IsNullOrWhiteSpace(value) && !origins.Any(o => string.Equals(o?.GetValue<string>(), value, StringComparison.OrdinalIgnoreCase)))
                        {
                            origins.Add(value);
                        }
                    }
                }

                if (includeWeb)
                {
                    var origin = $"http://{host}:{webPort}";
                    if (!origins.Any(o => string.Equals(o?.GetValue<string>(), origin, StringComparison.OrdinalIgnoreCase)))
                    {
                        origins.Add(origin);
                    }
                }

                var listenUrl = $"http://0.0.0.0:{serverPort}";
                var serverConfig = new JsonObject
                {
                    ["SystemConnectionString"] = @"Server=(localdb)\HomeBuhServer;Database=HB_Primary_System;Integrated Security=true;TrustServerCertificate=true",
                    ["DataDirectory"] = serviceDir,
                    ["LogDirectory"] = logsDir,
                    ["Server"] = new JsonObject { ["ListenUrls"] = listenUrl },
                    ["Jwt"] = jwt,
                    ["Cors"] = new JsonObject { ["AllowedOrigins"] = origins, ["AllowAnyOrigin"] = true }
                };
                WriteJson(serverConfigPath, serverConfig);
            }

            if (!string.IsNullOrWhiteSpace(userSid))
            {
                Directory.CreateDirectory(Path.Combine(usersDir, userSid.Trim()));
            }

            if (includeWeb && !string.IsNullOrWhiteSpace(webDir))
            {
                WriteWebFiles(webDir!, host, serverPort, webPort);
            }

            Console.WriteLine($"CONFIGURE OK: transport={transport}, server=http://{host}:{serverPort}, installation={installationJsonPath}, serverConfig={serverConfigPath ?? "-"}");
            return 0;
        }

        public static int ConfigureServer(string installDir, string dataRoot, string installationJsonPath)
        {
            var (transport, host, serverPort, webPort) = ReadInstallation(installationJsonPath);
            var serverConfig = Path.Combine(installDir, "Server", "appsettings.Production.json");
            return Configure(dataRoot, transport, host, serverPort, webPort, includeServer: true, includeWeb: false, installationJsonPath, serverConfig, webDir: null, userSid: null, preserveExisting: true);
        }

        public static int ConfigureWeb(string dataRoot, string installationJsonPath, string webDir, string? serverConfigPath)
        {
            var (transport, host, serverPort, webPort) = ReadInstallation(installationJsonPath);
            WebOriginAdd(serverConfigPath, $"http://{host}:{webPort}");
            return Configure(dataRoot, transport, host, serverPort, webPort, includeServer: false, includeWeb: true, installationJsonPath, serverConfigPath: null, webDir, userSid: null, preserveExisting: true);
        }

        private static void WebOriginAdd(string? serverConfigPath, string origin)
        {
            if (string.IsNullOrWhiteSpace(serverConfigPath) || !File.Exists(serverConfigPath))
            {
                return;
            }

            JsonObject? config;
            try
            {
                config = JsonNode.Parse(File.ReadAllText(serverConfigPath)) as JsonObject;
            }
            catch
            {
                return;
            }

            if (config is null)
            {
                return;
            }

            if (config["Cors"] is not JsonObject cors)
            {
                cors = new JsonObject();
                config["Cors"] = cors;
            }

            if (cors["AllowedOrigins"] is not JsonArray origins)
            {
                origins = new JsonArray();
                cors["AllowedOrigins"] = origins;
            }

            if (!origins.Any(o => string.Equals(o?.GetValue<string>(), origin, StringComparison.OrdinalIgnoreCase)))
            {
                origins.Add(origin);
            }

            WriteJson(serverConfigPath, config);
        }

        private static (string Transport, string Host, int ServerPort, int WebPort) ReadInstallation(string installationJsonPath)
        {
            try
            {
                if (File.Exists(installationJsonPath))
                {
                    var node = JsonNode.Parse(File.ReadAllText(installationJsonPath)) as JsonObject;
                    var transport = NormalizeTransport(node?["transport"]?.GetValue<string>()) ?? "inproc";
                    var host = node?["server"]?["host"]?.GetValue<string>();
                    var port = node?["server"]?["port"]?.GetValue<int>() ?? 5000;
                    var webPort = node?["web"]?["port"]?.GetValue<int>() ?? 8080;
                    return (transport, string.IsNullOrWhiteSpace(host) ? "localhost" : host!, port is >= 1 and <= 65535 ? port : 5000, webPort is >= 1 and <= 65535 ? webPort : 8080);
                }
            }
            catch
            {
            }

            return ("inproc", "localhost", 5000, 8080);
        }

        public static int RunServiceInit(string dataRoot, InitOptions options)
        {
            if (string.IsNullOrWhiteSpace(dataRoot))
            {
                throw new InvalidOperationException("Корень данных не задан (--data-dir).");
            }

            var root = Path.GetFullPath(dataRoot);
            var serviceDir = Path.Combine(root, "Service");
            var tempDir = Path.Combine(Path.GetDirectoryName(root.TrimEnd(Path.DirectorySeparatorChar)) ?? root, "Temp");
            Directory.CreateDirectory(tempDir);
            Directory.CreateDirectory(serviceDir);
            RunIcacls(tempDir, "/inheritance:r");
            Grant(tempDir, "*S-1-5-32-544:(OI)(CI)F", "*S-1-5-18:(OI)(CI)F", "*S-1-5-20:(OI)(CI)M");

            var configPath = Path.Combine(tempDir, "init.json");
            var statusPath = Path.Combine(tempDir, "init-status.json");
            var init = new InitOptions
            {
                Instance = "HomeBuhServer",
                DataDir = serviceDir,
                SystemDb = options.SystemDb,
                TenantDb = options.TenantDb,
                Tablespace = options.Tablespace,
                AdminUser = options.AdminUser,
                AdminPassword = options.AdminPassword
            };
            WriteJson(configPath, JsonSerializer.SerializeToNode(init, Json)!);
            TryDelete(statusPath);
            return RunOneShotService("HomeBuhInit", "service-init", configPath, statusPath, tempDir);
        }

        public static int RunServiceCleanup(string dataRoot)
        {
            if (string.IsNullOrWhiteSpace(dataRoot))
            {
                throw new InvalidOperationException("Корень данных не задан (--data-dir).");
            }

            var root = Path.GetFullPath(dataRoot);
            var tempDir = Path.Combine(Path.GetDirectoryName(root.TrimEnd(Path.DirectorySeparatorChar)) ?? root, "Temp");
            Directory.CreateDirectory(tempDir);
            RunIcacls(tempDir, "/inheritance:r");
            Grant(tempDir, "*S-1-5-32-544:(OI)(CI)F", "*S-1-5-18:(OI)(CI)F", "*S-1-5-20:(OI)(CI)M");

            var configPath = Path.Combine(tempDir, "cleanup.json");
            var statusPath = Path.Combine(tempDir, "cleanup-status.json");
            var cleanup = new CleanupOptions
            {
                Instance = "HomeBuhServer",
                DataDir = Path.Combine(root, "Service")
            };
            WriteJson(configPath, JsonSerializer.SerializeToNode(cleanup, Json)!);
            TryDelete(statusPath);
            var result = RunOneShotService("HomeBuhCleanup", "service-cleanup", configPath, statusPath, tempDir);
            if (result == 0)
            {
                DeleteUserDatabaseFiles(Path.Combine(root, "Users"));
            }

            return result;
        }

        private static void DeleteUserDatabaseFiles(string usersRoot)
        {
            if (!Directory.Exists(usersRoot))
            {
                return;
            }

            try
            {
                foreach (var file in Directory.EnumerateFiles(usersRoot, "*", SearchOption.AllDirectories))
                {
                    var extension = Path.GetExtension(file);
                    if (string.Equals(extension, ".mdf", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(extension, ".ldf", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(extension, ".ndf", StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            File.Delete(file);
                        }
                        catch (Exception ex)
                        {
                            Console.Error.WriteLine($"Cleanup user data warning: {file}: {ex.Message}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Cleanup user data warning: " + ex.Message);
            }
        }

        public static int WebDeploy(string webDir)
        {
            if (string.IsNullOrWhiteSpace(webDir) || !Directory.Exists(webDir))
            {
                throw new InvalidOperationException("Каталог Web UI не найден: " + webDir);
            }

            var compose = Path.Combine(webDir, "docker-compose.yml");
            var tar = Path.Combine(webDir, "homebuh-web-3.0.tar");
            if (File.Exists(tar))
            {
                var load = RunProcess("docker", new[] { "load", "-i", tar });
                Console.WriteLine(load);
                if (load.ExitCode != 0)
                {
                    throw new InvalidOperationException("docker load завершился с ошибкой: " + load.Output);
                }
            }

            var up = RunProcess("docker", new[] { "compose", "-f", compose, "up", "-d" });
            Console.WriteLine(up.Output);
            if (up.ExitCode != 0)
            {
                throw new InvalidOperationException("docker compose up завершился с ошибкой: " + up.Output);
            }

            Console.WriteLine("WEB DEPLOY OK: " + webDir);
            return 0;
        }

        public static int CleanupFiles(string? serverConfigPath, string? webDir)
        {
            var removed = new List<string>();
            if (!string.IsNullOrWhiteSpace(serverConfigPath) && File.Exists(serverConfigPath))
            {
                File.Delete(serverConfigPath);
                removed.Add(serverConfigPath);
            }

            if (!string.IsNullOrWhiteSpace(webDir) && Directory.Exists(webDir))
            {
                foreach (var name in new[] { "docker-compose.yml", "start-web.cmd", "stop-web.cmd" })
                {
                    var path = Path.Combine(webDir, name);
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                        removed.Add(path);
                    }
                }

                try
                {
                    if (!Directory.EnumerateFileSystemEntries(webDir).Any())
                    {
                        Directory.Delete(webDir);
                        removed.Add(webDir);
                    }
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("Cleanup files warning: " + ex.Message);
                }
            }

            Console.WriteLine(removed.Count == 0
                ? "CLEANUP FILES OK: nothing to remove"
                : "CLEANUP FILES OK: " + string.Join(", ", removed));
            return 0;
        }

        public const string FirewallRuleName = "HomeBuh Server (HTTP)";
        public const string WebFirewallRuleName = "HB 3.0 Web UI";

        public static int FirewallAdd(string host, int? serverPort, int? webPort = null)
        {
            if (!serverPort.HasValue && !webPort.HasValue)
            {
                Console.Error.WriteLine("Firewall add warning: не заданы порты.");
                return 1;
            }

            var result = 0;
            foreach (var rule in GetFirewallRules(host, serverPort, webPort))
            {
                result |= AddFirewallRule(rule.Name, rule.Port);
            }

            return result == 0 ? 0 : 1;
        }

        public static (string Name, int Port)[] GetFirewallRules(string host, int? serverPort, int? webPort)
        {
            var rules = new List<(string Name, int Port)>();
            if (serverPort.HasValue)
            {
                rules.Add((FirewallRuleName, NormalizeFirewallPort(serverPort.Value, 5000)));
            }

            if (webPort.HasValue)
            {
                rules.Add((WebFirewallRuleName, NormalizeFirewallPort(webPort.Value, 8080)));
            }

            return rules.ToArray();
        }

        public static int FirewallRemove()
        {
            foreach (var ruleName in new[] { FirewallRuleName, WebFirewallRuleName })
            {
                var result = RunProcess("netsh.exe", BuildFirewallRemoveArguments(ruleName));
                if (result.ExitCode != 0)
                {
                    Console.Error.WriteLine("Firewall remove warning: " + result.Output);
                }
            }

            Console.WriteLine("FIREWALL REMOVE OK");
            return 0;
        }

        public static string[] BuildFirewallAddArguments(string ruleName, int port)
            => new[]
            {
                "advfirewall", "firewall", "add", "rule",
                "name=" + ruleName,
                "dir=in",
                "action=allow",
                "protocol=TCP",
                "localport=" + port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "profile=any"
            };

        public static string[] BuildFirewallRemoveArguments(string ruleName)
            => new[]
            {
                "advfirewall", "firewall", "delete", "rule",
                "name=" + ruleName
            };

        private static int AddFirewallRule(string ruleName, int port)
        {
            RemoveFirewallRule(ruleName);
            var result = RunProcess("netsh.exe", BuildFirewallAddArguments(ruleName, port));
            if (result.ExitCode != 0)
            {
                Console.Error.WriteLine("Firewall add warning: " + result.Output);
                return 1;
            }

            Console.WriteLine($"FIREWALL OK: {ruleName}, port={port}");
            return 0;
        }

        private static void RemoveFirewallRule(string ruleName)
        {
            RunProcess("netsh.exe", BuildFirewallRemoveArguments(ruleName));
        }

        private static int NormalizeFirewallPort(int port, int fallback)
            => port is >= 1 and <= 65535 ? port : fallback;

        public static string CurrentUserSid()
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                var sid = identity.User?.Value;
                if (!string.IsNullOrWhiteSpace(sid))
                {
                    return sid!;
                }
            }
            catch
            {
            }

            return Environment.UserName;
        }

        private static void WriteWebFiles(string webDir, string host, int serverPort, int webPort)
        {
            Directory.CreateDirectory(webDir);
            var upstreamHost = IsLoopback(host) ? "host.docker.internal" : host;
            var compose = $"""
            services:
              web:
                image: hb-web:3.0
                ports:
                  - "{webPort}:8080"
                environment:
                  HB_API_BASE_URL: ""
                  HB_API_UPSTREAM: "http://{upstreamHost}:{serverPort}"
                extra_hosts:
                  - "host.docker.internal:host-gateway"
                restart: unless-stopped
            """;
            File.WriteAllText(Path.Combine(webDir, "docker-compose.yml"), compose, new UTF8Encoding(false));
            File.WriteAllText(
                Path.Combine(webDir, "start-web.cmd"),
                "@echo off\r\ncd /d \"%~dp0\"\r\ndocker compose up -d\r\n",
                Encoding.ASCII);
            File.WriteAllText(
                Path.Combine(webDir, "stop-web.cmd"),
                "@echo off\r\ncd /d \"%~dp0\"\r\ndocker compose down\r\n",
                Encoding.ASCII);
        }

        private static int RunOneShotService(string serviceName, string command, string configPath, string statusPath, string tempDir)
        {
            var exe = Environment.ProcessPath ?? throw new InvalidOperationException("Не удалось определить путь HB.Setup.exe.");
            var binPath = $"\"{exe}\" {command} --config \"{configPath}\" --status \"{statusPath}\"";
            var create = RunProcess("sc.exe", new[] { "create", serviceName, "binPath=", binPath, "obj=", "NT AUTHORITY\\NETWORK SERVICE", "start=", "demand" });
            if (create.ExitCode != 0)
            {
                throw new InvalidOperationException("Не удалось создать временную службу " + serviceName + ": " + create.Output);
            }

            try
            {
                var start = RunProcess("sc.exe", new[] { "start", serviceName });
                if (start.ExitCode != 0)
                {
                    throw new InvalidOperationException("Не удалось запустить временную службу " + serviceName + ": " + start.Output);
                }

                var deadline = DateTime.UtcNow.AddSeconds(120);
                while (DateTime.UtcNow < deadline)
                {
                    if (File.Exists(statusPath))
                    {
                        try
                        {
                            var node = JsonNode.Parse(File.ReadAllText(statusPath)) as JsonObject;
                            var success = node?["success"]?.GetValue<bool>() ?? false;
                            var message = node?["message"]?.GetValue<string>() ?? string.Empty;
                            if (success)
                            {
                                Console.WriteLine($"SERVICE INIT OK: {serviceName}: {message}");
                                return 0;
                            }

                            Console.Error.WriteLine($"SERVICE INIT FAIL: {serviceName}: {message}");
                            return 1;
                        }
                        catch
                        {
                        }
                    }

                    Thread.Sleep(500);
                }

                Console.Error.WriteLine($"SERVICE INIT FAIL: {serviceName}: таймаут ожидания статуса.");
                return 1;
            }
            finally
            {
                RunProcess("sc.exe", new[] { "stop", serviceName });
                RunProcess("sc.exe", new[] { "delete", serviceName });
                TryDelete(configPath);
                TryDelete(statusPath);
            }
        }

        private static (int ExitCode, string Output) RunProcess(string fileName, IEnumerable<string> arguments)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = fileName,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (var argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Не удалось запустить " + fileName);
            var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
            process.WaitForExit();
            return (process.ExitCode, output);
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
            }
        }

        public static (bool Success, string Message) RunInitCatching(InitOptions options)
        {
            try
            {
                Init(options);
                return (true, "init ok");
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public static (bool Success, string Message) RunCleanupCatching(CleanupOptions options)
        {
            try
            {
                Cleanup(options);
                return (true, "cleanup ok");
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public static InitOptions ReadInitOptions(string path)
        {
            var options = JsonSerializer.Deserialize<InitOptions>(File.ReadAllText(path), Json) ?? new InitOptions();
            if (string.IsNullOrWhiteSpace(options.DataDir))
            {
                throw new InvalidOperationException("В init.json не задан DataDir.");
            }

            return options;
        }

        public static CleanupOptions ReadCleanupOptions(string path)
        {
            return JsonSerializer.Deserialize<CleanupOptions>(File.ReadAllText(path), Json) ?? new CleanupOptions();
        }

        public static void WriteStatus(string path, bool success, string message)
        {
            var json = new JsonObject
            {
                ["success"] = success,
                ["message"] = message,
                ["timestamp"] = DateTimeOffset.Now.ToString("O")
            };
            WriteJson(path, json);
        }

        private static void DropHomeBuhDatabases(string masterConnectionString)
        {
            using var connection = new SqlConnection(masterConnectionString);
            connection.Open();
            var databases = new List<string>();
            using (var list = new SqlCommand("SELECT name FROM sys.databases WHERE name LIKE 'HB[_]%'", connection))
            using (var reader = list.ExecuteReader())
            {
                while (reader.Read())
                {
                    databases.Add(reader.GetString(0));
                }
            }

            foreach (var database in databases)
            {
                var escaped = database.Replace("]", "]]");
                using var command = new SqlCommand(
                    $"ALTER DATABASE [{escaped}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{escaped}];",
                    connection)
                {
                    CommandTimeout = 60
                };
                command.ExecuteNonQuery();
            }
        }

        public static string Sanitize(string name)
        {
            var builder = new StringBuilder();
            foreach (var c in name)
            {
                builder.Append(char.IsLetterOrDigit(c) ? c : '_');
            }

            return builder.Length == 0 ? "unnamed" : builder.ToString();
        }

        private static bool IsLoopback(string host)
            => string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
                || string.Equals(host, "127.0.0.1", StringComparison.Ordinal)
                || string.Equals(host, "::1", StringComparison.Ordinal);

        private static int? TryGetInt(JsonNode? node)
        {
            try
            {
                return node?.GetValue<int>();
            }
            catch
            {
                return null;
            }
        }

        private static string? NormalizeTransport(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            var trimmed = value.Trim();
            return string.Equals(trimmed, "http", StringComparison.OrdinalIgnoreCase)
                ? "http"
                : string.Equals(trimmed, "inproc", StringComparison.OrdinalIgnoreCase)
                    ? "inproc"
                    : null;
        }

        private static void WriteJson(string path, JsonNode node)
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(path, node.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        }

        private static void RunIcacls(string path, params string[] arguments)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "icacls",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            startInfo.ArgumentList.Add(path);
            foreach (var argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Не удалось запустить icacls.");
            var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException($"icacls {path} {string.Join(' ', arguments)} завершился с кодом {process.ExitCode}: {output}".Trim());
            }
        }

        private static void Grant(string path, params string[] grants)
        {
            var args = new List<string> { "/grant:r" };
            args.AddRange(grants);
            RunIcacls(path, args.ToArray());
        }
    }
}
