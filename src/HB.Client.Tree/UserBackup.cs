using System.Text;
using HB.Backup;

namespace HB.Client.Tree
{
    internal static class UserBackup
    {
        private static readonly object LogLock = new();

        public static void Schedule(EffectiveClientSettings settings, BackupSettings backup, string installationJsonPath)
        {
            if (!string.Equals(settings.Transport, "inproc", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (backup is null || !backup.IsConfigured || string.IsNullOrWhiteSpace(settings.DataDirectory))
            {
                return;
            }

            Task.Run(() => Run(settings, backup, installationJsonPath));
        }

        private static void Run(EffectiveClientSettings settings, BackupSettings backup, string installationJsonPath)
        {
            try
            {
                var instance = LocalDbInstance.TryGetInstanceName(settings.Master);
                if (instance is null)
                {
                    return;
                }

                var sid = InstallationSettingsService.CurrentUserSid();
                var scope = BackupPaths.ScopeUser(sid);
                var directory = BackupPaths.UserBackupDirectory(backup.ResolveDirectory(), sid);
                var latest = BackupRetention.FindLatestLocal(directory, scope);
                if (latest is not null && latest.Value.Date >= DateTime.Today)
                {
                    return;
                }

                var dataRoot = Path.GetDirectoryName(Path.GetFullPath(installationJsonPath)) ?? BackupPaths.DefaultDataRoot;
                var serverConfigPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    "SARAFF", "HB 3.0", "Server", "appsettings.Production.json");
                var request = new BackupRequest
                {
                    Scope = scope,
                    Instance = instance,
                    DataDirectory = settings.DataDirectory,
                    DataRoot = dataRoot,
                    BackupDirectory = directory,
                    Keep = backup.Keep,
                    IncludeSecrets = backup.IncludeSecrets,
                    IncludeLogs = backup.IncludeLogs,
                    InstallationJsonPath = File.Exists(installationJsonPath) ? installationJsonPath : null,
                    ServerConfigPath = File.Exists(serverConfigPath) ? serverConfigPath : null,
                    LogsDirectory = Path.Combine(dataRoot, "logs"),
                    ProductVersion = "3.0"
                };

                var result = BackupService.Create(request);
                WriteLog($"Backup OK: archive={result.ArchivePath}, databases={string.Join(",", result.Databases)}, size={result.SizeBytes}");
            }
            catch (Exception ex)
            {
                WriteLog("Backup failed: " + ex);
            }
        }

        private static void WriteLog(string message)
        {
            try
            {
                var directory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "SARAFF", "HB 3.0", "logs");
                Directory.CreateDirectory(directory);
                var path = Path.Combine(directory, "backup-" + DateTime.Now.ToString("yyyyMMdd") + ".log");
                var entry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}{Environment.NewLine}";
                lock (LogLock)
                {
                    File.AppendAllText(path, entry, Encoding.UTF8);
                }
            }
            catch
            {
            }
        }
    }
}
