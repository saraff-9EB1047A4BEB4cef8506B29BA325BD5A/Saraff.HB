using System.Diagnostics;
using System.Security.Cryptography;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using HB.Backup;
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

    public sealed class BackupCommandOptions
    {
        public string Scope { get; set; } = "user";
        public string InstallationJsonPath { get; set; } = BackupPaths.DefaultInstallationJson;
        public string? ServerConfigPath { get; set; }
        public string? BackupDirectory { get; set; }
        public int? Keep { get; set; }
        public bool IncludeSecrets { get; set; }
        public bool IncludeLogs { get; set; }
        public string? DataDir { get; set; }
        public string? Instance { get; set; }
        public string? UserSid { get; set; }
    }

    public sealed class RestoreCommandOptions
    {
        public string ArchivePath { get; set; } = string.Empty;
        public string Scope { get; set; } = "user";
        public string InstallationJsonPath { get; set; } = BackupPaths.DefaultInstallationJson;
        public string? ServerConfigPath { get; set; }
        public string? DataDir { get; set; }
        public string? Instance { get; set; }
        public bool NoSafetyBackup { get; set; }
        public bool IncludeSecrets { get; set; }
        public string? UserSid { get; set; }
    }

    public static class LocalDb
    {
        public const string Prefix = LocalDbInstance.Prefix;

        public static string NormalizeInstance(string value) => LocalDbInstance.NormalizeInstance(value);

        public static string MasterConnectionString(string instance) => LocalDbInstance.MasterConnectionString(instance);

        public static string DatabaseConnectionString(string instance, string database) => LocalDbInstance.DatabaseConnectionString(instance, database);

        public static void EnsureStarted(string instance) => LocalDbInstance.EnsureStarted(instance);

        public static bool InstanceExists(string instance) => LocalDbInstance.InstanceExists(instance);

        public static void StopAndDelete(string instance) => LocalDbInstance.StopAndDelete(instance);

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

            ResetDirectoryAcl(dataRoot, "*S-1-5-32-544:(OI)(CI)F", "*S-1-5-18:(OI)(CI)F", "*S-1-5-32-545:(X)");
            ResetDirectoryAcl(serviceDir, "*S-1-5-32-544:(OI)(CI)F", "*S-1-5-18:(OI)(CI)F", "*S-1-5-20:(OI)(CI)M");
            ResetDirectoryAcl(usersDir, "*S-1-5-32-544:(OI)(CI)F", "*S-1-5-18:(OI)(CI)F", "*S-1-3-0:(OI)(CI)F", "*S-1-5-32-545:(X,AD)");
            ResetDirectoryAcl(logs, "*S-1-5-32-544:(OI)(CI)F", "*S-1-5-18:(OI)(CI)F", "*S-1-5-20:(OI)(CI)M");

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
            JsonNode? existingBackup = null;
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
                        existingBackup = existing["backup"]?.DeepClone();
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
            if (existingBackup is not null)
            {
                installation["backup"] = existingBackup;
            }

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

                var existingServerBackup = existing?["Backup"]?.DeepClone();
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
                if (existingServerBackup is not null)
                {
                    serverConfig["Backup"] = existingServerBackup;
                }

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
            ResetDirectoryAcl(tempDir, "*S-1-5-32-544:(OI)(CI)F", "*S-1-5-18:(OI)(CI)F", "*S-1-5-20:(OI)(CI)M");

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
            ResetDirectoryAcl(tempDir, "*S-1-5-32-544:(OI)(CI)F", "*S-1-5-18:(OI)(CI)F", "*S-1-5-20:(OI)(CI)M");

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

        private static int RunOneShotService(string serviceName, string command, string configPath, string statusPath, string tempDir, string label = "SERVICE INIT", TimeSpan? timeout = null)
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

                var deadline = DateTime.UtcNow.Add(timeout ?? TimeSpan.FromSeconds(120));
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
                                Console.WriteLine($"{label} OK: {serviceName}: {message}");
                                return 0;
                            }

                            Console.Error.WriteLine($"{label} FAIL: {serviceName}: {message}");
                            return 1;
                        }
                        catch
                        {
                        }
                    }

                    Thread.Sleep(500);
                }

                Console.Error.WriteLine($"{label} FAIL: {serviceName}: таймаут ожидания статуса.");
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

        public static int ConfigureBackup(
            string installationJsonPath,
            string? serverConfigPath,
            string backupDirectory,
            string? dailyTime,
            int? keep,
            bool? enabled,
            bool? includeSecrets,
            bool? includeLogs,
            bool preserveExisting,
            string? userSid = null)
        {
            if (string.IsNullOrWhiteSpace(installationJsonPath))
            {
                throw new InvalidOperationException("Путь installation.json не задан (--installation-json).");
            }

            var installationPath = Path.GetFullPath(installationJsonPath);
            JsonObject installation;
            if (File.Exists(installationPath))
            {
                try
                {
                    installation = JsonNode.Parse(File.ReadAllText(installationPath)) as JsonObject ?? new JsonObject();
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException("Не удалось прочитать installation.json: " + ex.Message, ex);
                }
            }
            else
            {
                installation = new JsonObject();
            }

            var dataRoot = Path.GetDirectoryName(installationPath) ?? BackupPaths.DefaultDataRoot;
            var existing = installation["backup"] as JsonObject;
            var existingDirectory = TryGetString(existing?["directory"]);
            var hasExisting = !string.IsNullOrWhiteSpace(existingDirectory);

            if (preserveExisting && string.IsNullOrWhiteSpace(backupDirectory) && !hasExisting)
            {
                Console.WriteLine("CONFIGURE BACKUP OK: skipped (backup directory not configured).");
                return 0;
            }

            var preservedExisting = preserveExisting && hasExisting && string.IsNullOrWhiteSpace(backupDirectory);
            string fullDirectory;
            if (preservedExisting)
            {
                fullDirectory = Path.TrimEndingDirectorySeparator(
                    Path.GetFullPath(Environment.ExpandEnvironmentVariables(existingDirectory!.Trim())));
            }
            else
            {
                var targetDirectory = string.IsNullOrWhiteSpace(backupDirectory) ? existingDirectory : backupDirectory;
                if (string.IsNullOrWhiteSpace(targetDirectory))
                {
                    throw new InvalidOperationException("Каталог резервных копий не задан (--backup-dir).");
                }

                fullDirectory = BackupPaths.PrepareBackupDirectory(targetDirectory, dataRoot);
                PrepareBackupDirectoryAcl(fullDirectory, userSid);
            }

            string timeText;
            if (!preservedExisting && !string.IsNullOrWhiteSpace(dailyTime))
            {
                timeText = BackupSchedule.ParseDailyTime(dailyTime).ToString(@"hh\:mm");
            }
            else
            {
                timeText = BackupSchedule.NormalizeDailyTime(TryGetString(existing?["dailyTime"]));
            }

            int effectiveKeep;
            if (!preservedExisting && keep.HasValue)
            {
                if (keep.Value is < 1 or > 3650)
                {
                    throw new InvalidOperationException("Параметр --keep должен быть в диапазоне 1..3650.");
                }

                effectiveKeep = keep.Value;
            }
            else
            {
                var existingKeep = TryGetInt(existing?["keep"]);
                effectiveKeep = existingKeep is >= 1 and <= 3650 ? existingKeep!.Value : 14;
            }

            var effectiveEnabled = (preservedExisting ? null : enabled) ?? TryGetBool(existing?["enabled"]) ?? true;
            var effectiveSecrets = (preservedExisting ? null : includeSecrets) ?? TryGetBool(existing?["includeSecrets"]) ?? false;
            var effectiveLogs = (preservedExisting ? null : includeLogs) ?? TryGetBool(existing?["includeLogs"]) ?? false;

            installation["backup"] = new JsonObject
            {
                ["enabled"] = effectiveEnabled,
                ["directory"] = fullDirectory,
                ["dailyTime"] = timeText,
                ["keep"] = effectiveKeep,
                ["includeSecrets"] = effectiveSecrets,
                ["includeLogs"] = effectiveLogs
            };
            WriteJson(installationPath, installation);

            if (!string.IsNullOrWhiteSpace(serverConfigPath) && File.Exists(serverConfigPath))
            {
                try
                {
                    if (JsonNode.Parse(File.ReadAllText(serverConfigPath)) is JsonObject config)
                    {
                        config["Backup"] = new JsonObject
                        {
                            ["Enabled"] = effectiveEnabled,
                            ["Directory"] = fullDirectory,
                            ["DailyTime"] = timeText,
                            ["Keep"] = effectiveKeep,
                            ["IncludeSecrets"] = effectiveSecrets,
                            ["IncludeLogs"] = effectiveLogs
                        };
                        WriteJson(serverConfigPath, config);
                    }
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("Configure backup warning: не удалось обновить конфигурацию сервера: " + ex.Message);
                }
            }

            Console.WriteLine($"CONFIGURE BACKUP OK: directory={fullDirectory}, dailyTime={timeText}, keep={effectiveKeep}, installation={installationPath}");
            return 0;
        }

        public static int Backup(BackupCommandOptions options)
        {
            var scope = (options.Scope ?? "user").Trim().ToLowerInvariant();
            if (scope is not ("user" or "service" or "all"))
            {
                throw new InvalidOperationException("Параметр --scope должен быть user, service или all.");
            }

            var code = 0;
            if (scope is "service" or "all")
            {
                try
                {
                    code |= RunServiceBackupCommand(options);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("BACKUP FAIL (service): " + ex.Message);
                    code = 1;
                }
            }

            if (scope is "user" or "all")
            {
                try
                {
                    code |= RunUserBackupCommand(options);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("BACKUP FAIL (user): " + ex.Message);
                    code = 1;
                }
            }

            return code;
        }

        public static int VerifyBackup(string archivePath, string? instance)
        {
            if (string.IsNullOrWhiteSpace(archivePath))
            {
                throw new InvalidOperationException("Не задан путь к архиву резервной копии (--archive).");
            }

            BackupService.VerifyArchive(Path.GetFullPath(archivePath), instance);
            Console.WriteLine("VERIFY BACKUP OK: " + archivePath);
            return 0;
        }

        public static int Restore(RestoreCommandOptions options)
        {
            var scope = (options.Scope ?? "user").Trim().ToLowerInvariant();
            if (scope == "service")
            {
                return RunServiceRestoreCommand(options);
            }

            if (scope == "user")
            {
                return RunUserRestoreCommand(options);
            }

            throw new InvalidOperationException("Параметр --scope должен быть user или service.");
        }

        private static int RunUserBackupCommand(BackupCommandOptions options)
        {
            var installationPath = string.IsNullOrWhiteSpace(options.InstallationJsonPath)
                ? BackupPaths.DefaultInstallationJson
                : options.InstallationJsonPath;
            var info = ReadInstallationBackupInfo(installationPath);
            var sid = string.IsNullOrWhiteSpace(options.UserSid) ? CurrentUserSid() : options.UserSid!.Trim();
            var backupDirectory = !string.IsNullOrWhiteSpace(options.BackupDirectory)
                ? options.BackupDirectory!
                : info.Backup.Directory ?? string.Empty;
            if (string.IsNullOrWhiteSpace(backupDirectory))
            {
                throw new InvalidOperationException("Каталог резервных копий не задан: укажите --backup-dir или настройте backup.directory в installation.json.");
            }

            var instance = options.Instance;
            if (string.IsNullOrWhiteSpace(instance))
            {
                instance = LocalDbInstance.TryGetInstanceName(info.Master)
                    ?? LocalDbInstance.NormalizeInstance(string.IsNullOrWhiteSpace(info.Instance) ? "MSSQLLocalDB" : info.Instance!);
            }

            var dataDir = options.DataDir;
            if (string.IsNullOrWhiteSpace(dataDir))
            {
                var usersRoot = string.IsNullOrWhiteSpace(info.DataDirectory)
                    ? Path.Combine(BackupPaths.DefaultDataRoot, "Data", "Users")
                    : Path.GetFullPath(Environment.ExpandEnvironmentVariables(info.DataDirectory!));
                dataDir = Path.Combine(usersRoot, sid);
            }

            var keep = options.Keep ?? info.Backup.Keep;
            if (keep is < 1 or > 3650)
            {
                throw new InvalidOperationException("Параметр --keep должен быть в диапазоне 1..3650.");
            }

            var dataRoot = BackupPaths.ResolveDataRoot(null, installationPath);
            var serverConfigPath = string.IsNullOrWhiteSpace(options.ServerConfigPath)
                ? BackupPaths.DefaultServerConfig
                : options.ServerConfigPath!;
            var request = new BackupRequest
            {
                Scope = BackupPaths.ScopeUser(sid),
                Instance = instance!,
                DataDirectory = dataDir!,
                DataRoot = dataRoot,
                BackupDirectory = BackupPaths.UserBackupDirectory(backupDirectory, sid),
                Keep = keep,
                IncludeSecrets = options.IncludeSecrets || info.Backup.IncludeSecrets,
                IncludeLogs = options.IncludeLogs || info.Backup.IncludeLogs,
                InstallationJsonPath = File.Exists(installationPath) ? installationPath : null,
                ServerConfigPath = File.Exists(serverConfigPath) ? serverConfigPath : null,
                LogsDirectory = Path.Combine(dataRoot, "logs"),
                ProductVersion = HbProductInfo.VersionShort
            };

            var result = BackupService.Create(request, Console.WriteLine);
            Console.WriteLine($"BACKUP OK: {result.Summary}");
            return 0;
        }

        private static int RunServiceBackupCommand(BackupCommandOptions options)
        {
            var installationPath = string.IsNullOrWhiteSpace(options.InstallationJsonPath)
                ? BackupPaths.DefaultInstallationJson
                : options.InstallationJsonPath;
            var info = ReadInstallationBackupInfo(installationPath);
            var serverConfigPath = string.IsNullOrWhiteSpace(options.ServerConfigPath)
                ? BackupPaths.DefaultServerConfig
                : options.ServerConfigPath!;
            var server = ReadServerBackupInfo(serverConfigPath);
            var backupDirectory = !string.IsNullOrWhiteSpace(options.BackupDirectory)
                ? options.BackupDirectory!
                : info.Backup.Directory ?? string.Empty;
            if (string.IsNullOrWhiteSpace(backupDirectory))
            {
                throw new InvalidOperationException("Каталог резервных копий не задан: укажите --backup-dir или настройте backup.directory в installation.json.");
            }

            var dataRoot = BackupPaths.ResolveDataRoot(null, installationPath);
            var instance = options.Instance
                ?? LocalDbInstance.TryGetInstanceName(server.SystemConnectionString)
                ?? "HomeBuhServer";
            var dataDir = !string.IsNullOrWhiteSpace(options.DataDir)
                ? options.DataDir!
                : !string.IsNullOrWhiteSpace(server.DataDirectory)
                    ? server.DataDirectory!
                    : Path.Combine(dataRoot, "Data", "Service");
            var keep = options.Keep ?? info.Backup.Keep;
            if (keep is < 1 or > 3650)
            {
                throw new InvalidOperationException("Параметр --keep должен быть в диапазоне 1..3650.");
            }

            var request = new BackupRequest
            {
                Scope = BackupPaths.ScopeService,
                Instance = instance,
                DataDirectory = dataDir,
                DataRoot = dataRoot,
                BackupDirectory = backupDirectory,
                Keep = keep,
                IncludeSecrets = options.IncludeSecrets || info.Backup.IncludeSecrets,
                IncludeLogs = options.IncludeLogs || info.Backup.IncludeLogs,
                InstallationJsonPath = File.Exists(installationPath) ? installationPath : null,
                ServerConfigPath = File.Exists(serverConfigPath) ? serverConfigPath : null,
                LogsDirectory = !string.IsNullOrWhiteSpace(server.LogDirectory) ? server.LogDirectory! : Path.Combine(dataRoot, "logs"),
                StagingRoot = Path.Combine(dataRoot, "Temp"),
                ProductVersion = HbProductInfo.VersionShort
            };

            var tempDir = Path.Combine(dataRoot, "Temp");
            EnsureServiceTempDirectory(tempDir);
            var configPath = Path.Combine(tempDir, "backup.json");
            var statusPath = Path.Combine(tempDir, "backup-status.json");
            WriteJson(configPath, JsonSerializer.SerializeToNode(request, Json)!);
            TryDelete(statusPath);
            var code = RunOneShotService("HomeBuhBackup", "service-backup", configPath, statusPath, tempDir, "SERVICE BACKUP", TimeSpan.FromMinutes(60));
            if (code == 0)
            {
                Console.WriteLine("BACKUP OK: scope=service");
            }

            return code;
        }

        private static int RunUserRestoreCommand(RestoreCommandOptions options)
        {
            if (string.IsNullOrWhiteSpace(options.ArchivePath))
            {
                throw new InvalidOperationException("Не задан путь к архиву резервной копии (--archive).");
            }

            var installationPath = string.IsNullOrWhiteSpace(options.InstallationJsonPath)
                ? BackupPaths.DefaultInstallationJson
                : options.InstallationJsonPath;
            if (Process.GetProcessesByName("HB.Client.Tree").Length > 0)
            {
                throw new InvalidOperationException("Закройте настольный клиент HB перед восстановлением.");
            }

            var info = ReadInstallationBackupInfo(installationPath);
            var sid = string.IsNullOrWhiteSpace(options.UserSid) ? CurrentUserSid() : options.UserSid!.Trim();
            var instance = options.Instance;
            if (string.IsNullOrWhiteSpace(instance))
            {
                instance = LocalDbInstance.TryGetInstanceName(info.Master)
                    ?? LocalDbInstance.NormalizeInstance(string.IsNullOrWhiteSpace(info.Instance) ? "MSSQLLocalDB" : info.Instance!);
            }

            var dataDir = options.DataDir;
            if (string.IsNullOrWhiteSpace(dataDir))
            {
                var usersRoot = string.IsNullOrWhiteSpace(info.DataDirectory)
                    ? Path.Combine(BackupPaths.DefaultDataRoot, "Data", "Users")
                    : Path.GetFullPath(Environment.ExpandEnvironmentVariables(info.DataDirectory!));
                dataDir = Path.Combine(usersRoot, sid);
            }

            var dataRoot = BackupPaths.ResolveDataRoot(null, installationPath);
            var request = new RestoreRequest
            {
                ArchivePath = Path.GetFullPath(options.ArchivePath),
                Scope = BackupPaths.ScopeUser(sid),
                Instance = instance!,
                DataDirectory = dataDir!,
                DataRoot = dataRoot,
                InstallationJsonPath = File.Exists(installationPath) ? installationPath : null,
                SafetyBackupDirectory = string.IsNullOrWhiteSpace(info.Backup.Directory)
                    ? null
                    : BackupPaths.UserBackupDirectory(info.Backup.Directory!, sid),
                NoSafetyBackup = options.NoSafetyBackup,
                RestoreInstallationJson = false,
                IncludeSecrets = options.IncludeSecrets,
                ProductVersion = HbProductInfo.VersionShort
            };

            var result = RestoreService.Restore(request, Console.WriteLine);
            Console.WriteLine($"RESTORE OK: {result.Summary}");
            return 0;
        }

        private static int RunServiceRestoreCommand(RestoreCommandOptions options)
        {
            if (string.IsNullOrWhiteSpace(options.ArchivePath))
            {
                throw new InvalidOperationException("Не задан путь к архиву резервной копии (--archive).");
            }

            var installationPath = string.IsNullOrWhiteSpace(options.InstallationJsonPath)
                ? BackupPaths.DefaultInstallationJson
                : options.InstallationJsonPath;
            var info = ReadInstallationBackupInfo(installationPath);
            var serverConfigPath = string.IsNullOrWhiteSpace(options.ServerConfigPath)
                ? BackupPaths.DefaultServerConfig
                : options.ServerConfigPath!;
            var server = ReadServerBackupInfo(serverConfigPath);
            var dataRoot = BackupPaths.ResolveDataRoot(null, installationPath);
            var instance = options.Instance
                ?? LocalDbInstance.TryGetInstanceName(server.SystemConnectionString)
                ?? "HomeBuhServer";
            var dataDir = !string.IsNullOrWhiteSpace(options.DataDir)
                ? options.DataDir!
                : !string.IsNullOrWhiteSpace(server.DataDirectory)
                    ? server.DataDirectory!
                    : Path.Combine(dataRoot, "Data", "Service");

            var tempDir = Path.Combine(dataRoot, "Temp");
            EnsureServiceTempDirectory(tempDir);
            var archiveCopy = Path.Combine(tempDir, "restore-archive-" + Guid.NewGuid().ToString("N") + ".zip");
            File.Copy(Path.GetFullPath(options.ArchivePath), archiveCopy, overwrite: true);

            var request = new RestoreRequest
            {
                ArchivePath = archiveCopy,
                Scope = BackupPaths.ScopeService,
                Instance = instance,
                DataDirectory = dataDir,
                DataRoot = dataRoot,
                InstallationJsonPath = File.Exists(installationPath) ? installationPath : null,
                ServerConfigPath = File.Exists(serverConfigPath) ? serverConfigPath : null,
                LogsDirectory = !string.IsNullOrWhiteSpace(server.LogDirectory) ? server.LogDirectory! : Path.Combine(dataRoot, "logs"),
                SafetyBackupDirectory = string.IsNullOrWhiteSpace(info.Backup.Directory) ? null : info.Backup.Directory,
                NoSafetyBackup = options.NoSafetyBackup,
                RestoreInstallationJson = false,
                IncludeSecrets = options.IncludeSecrets,
                StagingRoot = tempDir,
                ProductVersion = HbProductInfo.VersionShort
            };

            var configPath = Path.Combine(tempDir, "restore.json");
            var statusPath = Path.Combine(tempDir, "restore-status.json");
            WriteJson(configPath, JsonSerializer.SerializeToNode(request, Json)!);
            TryDelete(statusPath);

            using var service = TryOpenService("HBSvc", out var serviceInstalled);
            var serviceWasRunning = serviceInstalled && service is not null && IsRunningState(service.Status);
            try
            {
                if (serviceInstalled && service is not null)
                {
                    StopWindowsService(service);
                }

                var code = RunOneShotService("HomeBuhRestore", "service-restore", configPath, statusPath, tempDir, "SERVICE RESTORE", TimeSpan.FromMinutes(60));
                if (code == 0)
                {
                    try
                    {
                        var previous = RestoreService.RestoreInstallationJson(Path.GetFullPath(options.ArchivePath), installationPath);
                        Console.WriteLine(previous is null
                            ? "RESTORE OK: scope=service"
                            : $"RESTORE OK: scope=service, installation={installationPath}, previous={previous}");
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine("RESTORE FAIL: не удалось восстановить installation.json: " + ex.Message);
                        code = 1;
                    }
                }

                return code;
            }
            finally
            {
                TryDelete(archiveCopy);
                if (serviceWasRunning && service is not null)
                {
                    StartWindowsService(service);
                }
            }
        }

        public static (bool Success, string Message) RunServiceBackupCatching(BackupRequest request)
        {
            try
            {
                var result = BackupService.Create(request);
                return (true, result.Summary);
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public static (bool Success, string Message) RunServiceRestoreCatching(RestoreRequest request)
        {
            try
            {
                var result = RestoreService.Restore(request);
                return (true, result.Summary);
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public static BackupRequest ReadBackupRequest(string path)
        {
            var request = JsonSerializer.Deserialize<BackupRequest>(File.ReadAllText(path), Json) ?? new BackupRequest();
            if (string.IsNullOrWhiteSpace(request.Instance))
            {
                throw new InvalidOperationException("В backup.json не задан Instance.");
            }

            if (string.IsNullOrWhiteSpace(request.BackupDirectory))
            {
                throw new InvalidOperationException("В backup.json не задан BackupDirectory.");
            }

            return request;
        }

        public static RestoreRequest ReadRestoreRequest(string path)
        {
            var request = JsonSerializer.Deserialize<RestoreRequest>(File.ReadAllText(path), Json) ?? new RestoreRequest();
            if (string.IsNullOrWhiteSpace(request.ArchivePath))
            {
                throw new InvalidOperationException("В restore.json не задан ArchivePath.");
            }

            return request;
        }

        private static void PrepareBackupDirectoryAcl(string directory, string? userSid)
        {
            try
            {
                Directory.CreateDirectory(directory);
                var ownerSid = string.IsNullOrWhiteSpace(userSid) ? CurrentUserSid() : userSid!.Trim();
                var ownerPrincipal = ownerSid.StartsWith("S-", StringComparison.OrdinalIgnoreCase) ? "*" + ownerSid : ownerSid;
                var ownerGrant = ownerPrincipal + ":(OI)(CI)F";

                ResetDirectoryAcl(directory,
                    ownerGrant,
                    "*S-1-5-32-544:(OI)(CI)F",
                    "*S-1-5-18:(OI)(CI)F",
                    "*S-1-5-20:(OI)(CI)M",
                    "*S-1-5-32-545:(X)");

                var usersDirectory = Path.Combine(directory, BackupPaths.UsersSubdirectoryName);
                Directory.CreateDirectory(usersDirectory);
                ResetDirectoryAcl(usersDirectory,
                    ownerGrant,
                    "*S-1-5-32-544:(OI)(CI)F",
                    "*S-1-5-18:(OI)(CI)F",
                    "*S-1-3-0:(OI)(CI)F",
                    "*S-1-5-32-545:(RX,AD)");
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Не удалось настроить права на каталог резервных копий: " + ex.Message, ex);
            }
        }

        private static void EnsureServiceTempDirectory(string tempDir)
        {
            Directory.CreateDirectory(tempDir);
            ResetDirectoryAcl(tempDir, "*S-1-5-32-544:(OI)(CI)F", "*S-1-5-18:(OI)(CI)F", "*S-1-5-20:(OI)(CI)M");
        }

        private static ServiceController? TryOpenService(string name, out bool installed)
        {
            var controller = new ServiceController(name);
            try
            {
                _ = controller.Status;
                installed = true;
                return controller;
            }
            catch
            {
                controller.Dispose();
                installed = false;
                return null;
            }
        }

        private static bool IsRunningState(ServiceControllerStatus status)
            => status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending or ServiceControllerStatus.PausePending;

        private static void StopWindowsService(ServiceController service)
        {
            try
            {
                if (IsRunningState(service.Status))
                {
                    service.Stop();
                    service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30));
                }
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Не удалось остановить службу " + service.ServiceName + ": " + ex.Message, ex);
            }
        }

        private static void StartWindowsService(ServiceController service)
        {
            try
            {
                service.Refresh();
                if (service.Status == ServiceControllerStatus.Stopped)
                {
                    service.Start();
                    service.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Restore warning: не удалось запустить службу " + service.ServiceName + ": " + ex.Message);
            }
        }

        private sealed class InstallationBackupInfo
        {
            public string? Instance { get; set; }
            public string? Master { get; set; }
            public string? DataDirectory { get; set; }
            public BackupSettings Backup { get; set; } = new();
        }

        private sealed class InstallationDto
        {
            public InstallationDatabaseDto? Database { get; set; }
            public BackupSettings? Backup { get; set; }
        }

        private sealed class InstallationDatabaseDto
        {
            public string? Instance { get; set; }
            public string? Master { get; set; }
            public string? DataDirectory { get; set; }
        }

        private sealed class ServerBackupInfo
        {
            public string? SystemConnectionString { get; set; }
            public string? DataDirectory { get; set; }
            public string? LogDirectory { get; set; }
        }

        private static InstallationBackupInfo ReadInstallationBackupInfo(string installationJsonPath)
        {
            var info = new InstallationBackupInfo();
            try
            {
                if (File.Exists(installationJsonPath))
                {
                    var dto = JsonSerializer.Deserialize<InstallationDto>(File.ReadAllText(installationJsonPath), Json);
                    if (dto is not null)
                    {
                        info.Instance = dto.Database?.Instance;
                        info.Master = dto.Database?.Master;
                        info.DataDirectory = dto.Database?.DataDirectory;
                        info.Backup = dto.Backup ?? new BackupSettings();
                    }
                }
            }
            catch
            {
            }

            info.Backup.Normalize();
            return info;
        }

        private static ServerBackupInfo ReadServerBackupInfo(string serverConfigPath)
        {
            try
            {
                if (File.Exists(serverConfigPath))
                {
                    return JsonSerializer.Deserialize<ServerBackupInfo>(File.ReadAllText(serverConfigPath), Json) ?? new ServerBackupInfo();
                }
            }
            catch
            {
            }

            return new ServerBackupInfo();
        }

        private static string? TryGetString(JsonNode? node)
        {
            try
            {
                return node?.GetValue<string>();
            }
            catch
            {
                return null;
            }
        }

        private static bool? TryGetBool(JsonNode? node)
        {
            try
            {
                return node?.GetValue<bool>();
            }
            catch
            {
                return null;
            }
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

        private static void ResetDirectoryAcl(string path, params string[] grants)
        {
            try
            {
                Grant(path, grants);
            }
            catch
            {
                try
                {
                    RunProcess("takeown.exe", new[] { "/F", path });
                }
                catch
                {
                }

                Grant(path, grants);
            }

            RunIcacls(path, "/inheritance:r");
        }
    }
}
