using System.Globalization;

namespace HB.Backup
{
    public sealed class RestoreRequest
    {
        public string ArchivePath { get; set; } = string.Empty;

        public string Scope { get; set; } = BackupPaths.ScopeService;

        public string Instance { get; set; } = string.Empty;

        public string DataDirectory { get; set; } = string.Empty;

        public string DataRoot { get; set; } = string.Empty;

        public string? InstallationJsonPath { get; set; }

        public string? ServerConfigPath { get; set; }

        public string? LogsDirectory { get; set; }

        public string? SafetyBackupDirectory { get; set; }

        public bool NoSafetyBackup { get; set; }

        public bool RestoreInstallationJson { get; set; } = true;

        public bool IncludeSecrets { get; set; }

        public string? StagingRoot { get; set; }

        public string? ProductVersion { get; set; }

        public DateTimeOffset? Now { get; set; }
    }

    public sealed class RestoreResult
    {
        public IReadOnlyList<string> RestoredDatabases { get; set; } = Array.Empty<string>();

        public string? SafetyArchivePath { get; set; }

        public bool InstallationJsonRestored { get; set; }

        public string? PreviousInstallationJsonPath { get; set; }

        public IReadOnlyList<string> Warnings { get; set; } = Array.Empty<string>();

        public string Summary => $"databases={string.Join(",", RestoredDatabases)}, safety={SafetyArchivePath ?? "-"}, installation={(InstallationJsonRestored ? "restored" : "kept")}";
    }

    public static class RestoreService
    {
        public static RestoreResult Restore(RestoreRequest request, Action<string>? log = null)
        {
            if (request is null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (string.IsNullOrWhiteSpace(request.ArchivePath))
            {
                throw new InvalidOperationException("Не задан путь к архиву резервной копии.");
            }

            if (string.IsNullOrWhiteSpace(request.Instance))
            {
                throw new InvalidOperationException("Не задан экземпляр LocalDB.");
            }

            if (string.IsNullOrWhiteSpace(request.DataDirectory))
            {
                throw new InvalidOperationException("Не задан каталог данных.");
            }

            var archivePath = Path.GetFullPath(request.ArchivePath);
            var scope = BackupPaths.SanitizeScopePart(request.Scope);
            using var mutex = new Mutex(false, "Global\\SARAFF.HB.Backup." + scope);
            var acquired = false;
            try
            {
                try
                {
                    acquired = mutex.WaitOne(0);
                }
                catch (AbandonedMutexException)
                {
                    acquired = true;
                }

                if (!acquired)
                {
                    throw new InvalidOperationException("Резервное копирование или восстановление уже выполняется.");
                }

                var stagingBase = string.IsNullOrWhiteSpace(request.StagingRoot)
                    ? Path.Combine(Path.GetTempPath(), "SARAFF", "HB")
                    : request.StagingRoot!;
                var staging = Path.Combine(stagingBase, "restore-" + Guid.NewGuid().ToString("N"));
                var extracted = Path.Combine(staging, "extracted");
                try
                {
                    Directory.CreateDirectory(staging);
                    var manifest = BackupArchive.Extract(archivePath, extracted);
                    if (!string.Equals(manifest.Scope, scope, StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(manifest.Scope, "pre-restore-" + scope, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException($"Архив создан для другого контура: {manifest.Scope} (ожидается {scope}).");
                    }

                    LocalDbInstance.EnsureStarted(request.Instance);
                    var masterConnectionString = LocalDbInstance.MasterConnectionString(request.Instance);
                    var dataDirectory = Path.GetFullPath(request.DataDirectory);
                    var warnings = new List<string>();

                    foreach (var database in manifest.Databases)
                    {
                        BackupArchive.ValidateDatabaseName(database.Name);
                        var backupFile = BackupArchive.ResolveSafePath(extracted, database.BackupFile);
                        SqlDatabaseBackup.VerifyBackup(masterConnectionString, backupFile);
                    }

                    string? safetyArchivePath = null;
                    if (!request.NoSafetyBackup)
                    {
                        var existing = SqlDatabaseBackup.ListDatabases(masterConnectionString);
                        if (existing.Count > 0)
                        {
                            var safetyDirectory = string.IsNullOrWhiteSpace(request.SafetyBackupDirectory)
                                ? Path.GetDirectoryName(archivePath)!
                                : Path.GetFullPath(request.SafetyBackupDirectory!);
                            log?.Invoke("safety backup before restore: " + safetyDirectory);
                            var safety = BackupService.Create(new BackupRequest
                            {
                                Scope = "pre-restore-" + scope,
                                Instance = request.Instance,
                                DataDirectory = dataDirectory,
                                DataRoot = request.DataRoot,
                                BackupDirectory = safetyDirectory,
                                Keep = 0,
                                IncludeSecrets = request.IncludeSecrets,
                                InstallationJsonPath = request.InstallationJsonPath,
                                ServerConfigPath = request.ServerConfigPath,
                                LogsDirectory = request.LogsDirectory,
                                StagingRoot = stagingBase,
                                ProductVersion = request.ProductVersion,
                                Now = request.Now,
                                AllowEmptyDatabases = true
                            }, log);
                            safetyArchivePath = safety.ArchivePath;
                            warnings.AddRange(safety.Warnings);
                        }
                    }

                    Directory.CreateDirectory(dataDirectory);
                    var restored = new List<string>();
                    foreach (var database in manifest.Databases)
                    {
                        log?.Invoke("restore database: " + database.Name);
                        var backupFile = BackupArchive.ResolveSafePath(extracted, database.BackupFile);
                        var dataFile = Path.Combine(dataDirectory, database.Name + ".mdf");
                        var logFile = Path.Combine(dataDirectory, database.Name + "_log.ldf");
                        SqlDatabaseBackup.RestoreDatabase(masterConnectionString, backupFile, database.Name, dataFile, logFile);
                        restored.Add(database.Name);
                    }

                    var installationRestored = false;
                    string? previousInstallation = null;
                    if (request.RestoreInstallationJson && !string.IsNullOrWhiteSpace(request.InstallationJsonPath))
                    {
                        var extractedInstallation = Path.Combine(extracted, "config", "installation.json");
                        if (File.Exists(extractedInstallation))
                        {
                            previousInstallation = RestoreInstallationJsonFile(extractedInstallation, request.InstallationJsonPath!, request.Now);
                            installationRestored = true;
                        }
                    }

                    return new RestoreResult
                    {
                        RestoredDatabases = restored,
                        SafetyArchivePath = safetyArchivePath,
                        InstallationJsonRestored = installationRestored,
                        PreviousInstallationJsonPath = previousInstallation,
                        Warnings = warnings
                    };
                }
                finally
                {
                    TryDeleteDirectory(staging);
                }
            }
            finally
            {
                if (acquired)
                {
                    mutex.ReleaseMutex();
                }
            }
        }

        public static string? RestoreInstallationJson(string archivePath, string installationJsonPath, DateTimeOffset? now = null)
        {
            if (string.IsNullOrWhiteSpace(archivePath))
            {
                throw new InvalidOperationException("Не задан путь к архиву резервной копии.");
            }

            if (string.IsNullOrWhiteSpace(installationJsonPath))
            {
                throw new InvalidOperationException("Не задан путь к installation.json.");
            }

            if (!File.Exists(archivePath))
            {
                throw new InvalidOperationException("Архив резервной копии не найден: " + archivePath);
            }

            BackupArchive.Verify(archivePath);
            var bytes = BackupArchive.ReadEntryBytes(archivePath, "config/installation.json");
            if (bytes is null)
            {
                return null;
            }

            var target = Path.GetFullPath(installationJsonPath);
            var targetDirectory = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(targetDirectory))
            {
                Directory.CreateDirectory(targetDirectory);
            }

            string? previous = null;
            if (File.Exists(target))
            {
                var timestamp = (now ?? DateTimeOffset.Now).ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                previous = target + ".pre-restore-" + timestamp;
                File.Copy(target, previous, overwrite: true);
            }

            File.WriteAllBytes(target, bytes);
            return previous;
        }

        private static string? RestoreInstallationJsonFile(string extractedSource, string targetPath, DateTimeOffset? now)
        {
            var target = Path.GetFullPath(targetPath);
            var targetDirectory = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(targetDirectory))
            {
                Directory.CreateDirectory(targetDirectory);
            }

            string? previous = null;
            if (File.Exists(target))
            {
                var timestamp = (now ?? DateTimeOffset.Now).ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                previous = target + ".pre-restore-" + timestamp;
                File.Copy(target, previous, overwrite: true);
            }

            File.Copy(extractedSource, target, overwrite: true);
            return previous;
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, recursive: true);
                }
            }
            catch
            {
            }
        }
    }
}
