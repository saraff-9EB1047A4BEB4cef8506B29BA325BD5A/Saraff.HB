using HB.Backup;
using HB.Bootstrap;

namespace HB.Server
{
    public static class ServerBackup
    {
        public static BackupRequest CreateRequest(IConfiguration configuration, BackupOptions options, DateTimeOffset? now = null)
        {
            var systemConnectionString = configuration["SystemConnectionString"]
                ?? "Server=(localdb)\\HomeBuhServer;Database=HB_Primary_System;Integrated Security=true;TrustServerCertificate=true";
            var instance = LocalDbInstance.TryGetInstanceName(systemConnectionString) ?? "HomeBuhServer";
            var dataDirectory = configuration["DataDirectory"];
            if (string.IsNullOrWhiteSpace(dataDirectory))
            {
                dataDirectory = Path.Combine(BackupPaths.DefaultDataRoot, "Data", "Service");
            }

            var logDirectory = configuration["LogDirectory"];
            if (string.IsNullOrWhiteSpace(logDirectory))
            {
                logDirectory = Path.Combine(BackupPaths.DefaultDataRoot, "logs");
            }

            var serverConfigPath = Path.Combine(AppContext.BaseDirectory, "appsettings.Production.json");
            return new BackupRequest
            {
                Scope = BackupPaths.ScopeService,
                Instance = instance,
                DataDirectory = dataDirectory!,
                DataRoot = BackupPaths.DefaultDataRoot,
                BackupDirectory = options.Directory ?? string.Empty,
                Keep = options.Keep,
                IncludeSecrets = options.IncludeSecrets,
                IncludeLogs = options.IncludeLogs,
                InstallationJsonPath = File.Exists(BackupPaths.DefaultInstallationJson) ? BackupPaths.DefaultInstallationJson : null,
                ServerConfigPath = File.Exists(serverConfigPath) ? serverConfigPath : null,
                LogsDirectory = logDirectory,
                StagingRoot = BackupPaths.DefaultTempRoot,
                ProductVersion = HbProductInfo.VersionShort,
                Now = now
            };
        }
    }
}
