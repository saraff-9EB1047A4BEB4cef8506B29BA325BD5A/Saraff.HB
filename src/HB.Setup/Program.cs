using System.Globalization;
using System.Text.Json;
using HB.Backup;

namespace HB.Setup
{
    public static class Program
    {
        public static async Task<int> Main(string[] args)
        {
            if (args.Length == 0 || args[0] is "--help" or "-h" or "/?")
            {
                PrintUsage();
                return args.Length == 0 ? 1 : 0;
            }

            var command = args[0].ToLowerInvariant();
            var reader = new ArgumentReader(args, 1);

            try
            {
                switch (command)
                {
                    case "init":
                        return SetupOperations.Init(ReadInit(reader, requirePassword: false));
                    case "verify":
                        return SetupOperations.Verify(ReadInit(reader, requirePassword: false));
                    case "init-tablespace":
                        return SetupOperations.InitTablespace(ReadInit(reader, requirePassword: false), reader.Get("name") ?? string.Empty);
                    case "prepare":
                        return SetupOperations.Prepare(
                            reader.Get("data-dir") ?? string.Empty,
                            reader.Get("user-sid"),
                            reader.Get("logs-dir"));
                    case "configure":
                        return SetupOperations.Configure(
                            reader.Get("data-dir") ?? string.Empty,
                            reader.Get("transport", "inproc"),
                            reader.Get("server-host", "localhost"),
                            reader.GetIntStrict("server-port", 5000),
                            reader.GetIntStrict("web-port", 8080),
                            reader.Has("include-server") || reader.Has("server"),
                            reader.Has("include-web") || reader.Has("web"),
                            reader.Get("installation-json") ?? string.Empty,
                            reader.Get("server-config"),
                            reader.Get("web-dir"),
                            reader.Get("user-sid"),
                            reader.Has("preserve-existing"));
                    case "configure-server":
                        return SetupOperations.ConfigureServer(
                            reader.Get("install-dir") ?? string.Empty,
                            reader.Get("data-dir") ?? string.Empty,
                            reader.Get("installation-json") ?? string.Empty);
                    case "configure-web":
                        return SetupOperations.ConfigureWeb(
                            reader.Get("data-dir") ?? string.Empty,
                            reader.Get("installation-json") ?? string.Empty,
                            reader.Get("web-dir") ?? string.Empty,
                            reader.Get("server-config"));
                    case "run-service-init":
                        return SetupOperations.RunServiceInit(
                            reader.Get("data-dir") ?? string.Empty,
                            ReadInit(reader, requirePassword: false));
                    case "run-service-cleanup":
                        return SetupOperations.RunServiceCleanup(reader.Get("data-dir") ?? string.Empty);
                    case "web-deploy":
                        return SetupOperations.WebDeploy(reader.Get("web-dir") ?? string.Empty);
                    case "cleanup-files":
                        return SetupOperations.CleanupFiles(
                            reader.Get("server-config"),
                            reader.Get("web-dir"));
                    case "firewall-add":
                    {
                        var hasServerPort = reader.Has("port");
                        var hasWebPort = reader.Has("web-port");
                        if (!hasServerPort && !hasWebPort)
                        {
                            hasServerPort = true;
                        }

                        return SetupOperations.FirewallAdd(
                            reader.Get("host", "localhost"),
                            hasServerPort ? reader.GetInt("port", 5000) : null,
                            hasWebPort ? reader.GetInt("web-port", 8080) : null);
                    }
                    case "firewall-remove":
                        return SetupOperations.FirewallRemove();
                    case "service-init":
                    {
                        var config = reader.Get("config") ?? throw new InvalidOperationException("Не задан --config.");
                        var status = reader.Get("status") ?? throw new InvalidOperationException("Не задан --status.");
                        return await SetupServiceHost.RunAsync(
                            "HomeBuhInit",
                            config,
                            status,
                            _ => SetupOperations.RunInitCatching(SetupOperations.ReadInitOptions(config)));
                    }
                    case "service-cleanup":
                    {
                        var config = reader.Get("config") ?? throw new InvalidOperationException("Не задан --config.");
                        var status = reader.Get("status") ?? throw new InvalidOperationException("Не задан --status.");
                        return await SetupServiceHost.RunAsync(
                            "HomeBuhCleanup",
                            config,
                            status,
                            _ => SetupOperations.RunCleanupCatching(SetupOperations.ReadCleanupOptions(config)));
                    }
                    case "configure-backup":
                    {
                        var enabled = reader.Has("disabled") ? false : reader.Has("enabled") ? true : (bool?)null;
                        var includeSecrets = reader.Has("include-secrets") ? true : (bool?)null;
                        var includeLogs = reader.Has("include-logs") ? true : (bool?)null;
                        return SetupOperations.ConfigureBackup(
                            reader.Get("installation-json") ?? BackupPaths.DefaultInstallationJson,
                            reader.Get("server-config") ?? BackupPaths.DefaultServerConfig,
                            reader.Get("backup-dir") ?? string.Empty,
                            reader.Get("daily-time"),
                            reader.Has("keep") ? reader.GetIntStrict("keep", 14) : null,
                            enabled,
                            includeSecrets,
                            includeLogs,
                            reader.Has("preserve-existing"),
                            reader.Get("user-sid"));
                    }
                    case "backup":
                        return SetupOperations.Backup(new BackupCommandOptions
                        {
                            Scope = reader.Get("scope", "user"),
                            InstallationJsonPath = reader.Get("installation-json") ?? BackupPaths.DefaultInstallationJson,
                            ServerConfigPath = reader.Get("server-config"),
                            BackupDirectory = reader.Get("backup-dir"),
                            Keep = reader.Has("keep") ? reader.GetIntStrict("keep", 14) : null,
                            IncludeSecrets = reader.Has("include-secrets"),
                            IncludeLogs = reader.Has("include-logs"),
                            DataDir = reader.Get("data-dir"),
                            Instance = reader.Get("instance"),
                            UserSid = reader.Get("user-sid")
                        });
                    case "verify-backup":
                        return SetupOperations.VerifyBackup(reader.Get("archive") ?? string.Empty, reader.Get("instance"));
                    case "restore":
                        return SetupOperations.Restore(new RestoreCommandOptions
                        {
                            ArchivePath = reader.Get("archive") ?? string.Empty,
                            Scope = reader.Get("scope", "user"),
                            InstallationJsonPath = reader.Get("installation-json") ?? BackupPaths.DefaultInstallationJson,
                            ServerConfigPath = reader.Get("server-config"),
                            DataDir = reader.Get("data-dir"),
                            Instance = reader.Get("instance"),
                            NoSafetyBackup = reader.Has("no-safety-backup"),
                            IncludeSecrets = reader.Has("include-secrets"),
                            UserSid = reader.Get("user-sid")
                        });
                    case "service-backup":
                    {
                        var config = reader.Get("config") ?? throw new InvalidOperationException("Не задан --config.");
                        var status = reader.Get("status") ?? throw new InvalidOperationException("Не задан --status.");
                        return await SetupServiceHost.RunAsync(
                            "HomeBuhBackup",
                            config,
                            status,
                            _ => SetupOperations.RunServiceBackupCatching(SetupOperations.ReadBackupRequest(config)));
                    }
                    case "service-restore":
                    {
                        var config = reader.Get("config") ?? throw new InvalidOperationException("Не задан --config.");
                        var status = reader.Get("status") ?? throw new InvalidOperationException("Не задан --status.");
                        return await SetupServiceHost.RunAsync(
                            "HomeBuhRestore",
                            config,
                            status,
                            _ => SetupOperations.RunServiceRestoreCatching(SetupOperations.ReadRestoreRequest(config)));
                    }
                    default:
                        Console.Error.WriteLine("Неизвестная команда: " + command);
                        PrintUsage();
                        return 1;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("ERROR: " + ex.Message);
                if (Environment.GetEnvironmentVariable("HB_SETUP_DEBUG") == "1")
                {
                    Console.Error.WriteLine(ex);
                }

                return 1;
            }
        }

        private static InitOptions ReadInit(ArgumentReader reader, bool requirePassword = true)
        {
            var options = new InitOptions
            {
                Instance = reader.Get("instance", "MSSQLLocalDB"),
                DataDir = reader.Get("data-dir") ?? string.Empty,
                DataRoot = reader.Get("data-root") ?? string.Empty,
                SystemDb = reader.Get("system-db", "HB_Primary_System"),
                TenantDb = reader.Get("tenant-db", "HB_Primary_Work"),
                Tablespace = reader.Get("tablespace", "primary"),
                AdminUser = reader.Get("admin", "admin"),
                AdminPassword = reader.Get("password") ?? string.Empty
            };

            if (requirePassword && string.IsNullOrWhiteSpace(options.AdminPassword))
            {
                throw new InvalidOperationException("Не задан пароль администратора (--password).");
            }

            return options;
        }

        private static void PrintUsage()
        {
            Console.WriteLine("HB.Setup <command> [options]");
            Console.WriteLine("  init --data-dir <dir> | --data-root <root> --password <pwd> [--instance MSSQLLocalDB] [--system-db ...] [--tenant-db ...] [--tablespace primary] [--admin admin]");
            Console.WriteLine("  verify --data-dir <dir> [--instance ...] [--admin admin] [--password <pwd>]");
            Console.WriteLine("  init-tablespace --data-dir <dir> --name <name> [--instance ...]");
            Console.WriteLine("  prepare --data-dir <root> [--user-sid <sid>] [--logs-dir <dir>]");
            Console.WriteLine("  configure --data-dir <root> --installation-json <path> [--server-config <path>] [--include-server] [--include-web] [--web-dir <dir>] [--transport inproc|http] [--server-host localhost] [--server-port 5000] [--web-port 8080] [--user-sid <sid>] [--preserve-existing]");
            Console.WriteLine("  configure-server --install-dir <dir> --data-dir <root> --installation-json <path>");
            Console.WriteLine("  configure-web --data-dir <root> --installation-json <path> --web-dir <dir> [--server-config <path>]");
            Console.WriteLine("  run-service-init --data-dir <root> [--password <pwd>] [--admin admin] [--system-db ...] [--tenant-db ...] [--tablespace primary]");
            Console.WriteLine("  run-service-cleanup --data-dir <root>");
            Console.WriteLine("  web-deploy --web-dir <dir>");
            Console.WriteLine("  cleanup-files [--server-config <path>] [--web-dir <dir>]");
            Console.WriteLine("  firewall-add [--host <host> --port <port>] [--web-port <port>]");
            Console.WriteLine("  firewall-remove");
            Console.WriteLine("  configure-backup --installation-json <path> [--server-config <path>] --backup-dir <dir> [--daily-time HH:mm] [--keep <n>] [--enabled|--disabled] [--include-secrets] [--include-logs] [--user-sid <sid>] [--preserve-existing]");
            Console.WriteLine("  backup [--scope user|service|all] [--installation-json <path>] [--backup-dir <dir>] [--keep <n>] [--include-secrets] [--include-logs] [--data-dir <dir>] [--instance <name>] [--user-sid <sid>]");
            Console.WriteLine("  verify-backup --archive <zip> [--instance <name>]");
            Console.WriteLine("  restore --archive <zip> --scope user|service [--installation-json <path>] [--data-dir <dir>] [--instance <name>] [--no-safety-backup] [--include-secrets] [--user-sid <sid>]");
            Console.WriteLine("  service-init --config <init.json> --status <status.json>");
            Console.WriteLine("  service-cleanup --config <cleanup.json> --status <status.json>");
            Console.WriteLine("  service-backup --config <backup.json> --status <status.json>");
            Console.WriteLine("  service-restore --config <restore.json> --status <status.json>");
        }
    }
}
