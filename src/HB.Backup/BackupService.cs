using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace HB.Backup
{
    public sealed class BackupRequest
    {
        public string Scope { get; set; } = BackupPaths.ScopeService;

        public string Instance { get; set; } = "MSSQLLocalDB";

        public string DataDirectory { get; set; } = string.Empty;

        public string DataRoot { get; set; } = string.Empty;

        public string BackupDirectory { get; set; } = string.Empty;

        public int Keep { get; set; } = 14;

        public bool IncludeSecrets { get; set; }

        public bool IncludeLogs { get; set; }

        public string? InstallationJsonPath { get; set; }

        public string? ServerConfigPath { get; set; }

        public string? LogsDirectory { get; set; }

        public string? StagingRoot { get; set; }

        public string? ProductVersion { get; set; }

        public DateTimeOffset? Now { get; set; }

        public bool AllowEmptyDatabases { get; set; }
    }

    public sealed class BackupResult
    {
        public string ArchivePath { get; set; } = string.Empty;

        public string Scope { get; set; } = string.Empty;

        public IReadOnlyList<string> Databases { get; set; } = Array.Empty<string>();

        public long SizeBytes { get; set; }

        public DateTimeOffset CreatedAtUtc { get; set; }

        public IReadOnlyList<string> Warnings { get; set; } = Array.Empty<string>();

        public string Summary => $"archive={ArchivePath}, scope={Scope}, databases={string.Join(",", Databases)}, size={SizeBytes}";
    }

    public static class BackupService
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        public static BackupResult Create(BackupRequest request, Action<string>? log = null)
        {
            if (request is null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (string.IsNullOrWhiteSpace(request.Instance))
            {
                throw new InvalidOperationException("Не задан экземпляр LocalDB.");
            }

            var scope = BackupPaths.SanitizeScopePart(request.Scope);
            var dataRoot = BackupPaths.ResolveDataRoot(request.DataRoot, request.InstallationJsonPath);
            var backupDirectory = BackupPaths.PrepareBackupDirectory(request.BackupDirectory, dataRoot);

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
                    throw new InvalidOperationException("Резервное копирование уже выполняется.");
                }

                var stagingBase = string.IsNullOrWhiteSpace(request.StagingRoot)
                    ? Path.Combine(Path.GetTempPath(), "SARAFF", "HB")
                    : request.StagingRoot!;
                var staging = Path.Combine(stagingBase, "backup-" + Guid.NewGuid().ToString("N"));
                var tempZip = Path.Combine(backupDirectory, "backup-" + Guid.NewGuid().ToString("N") + ".tmp");
                try
                {
                    Directory.CreateDirectory(staging);
                    log?.Invoke("staging: " + staging);

                    LocalDbInstance.EnsureStarted(request.Instance);
                    var masterConnectionString = LocalDbInstance.MasterConnectionString(request.Instance);
                    var databases = SqlDatabaseBackup.ListDatabases(masterConnectionString);
                    if (databases.Count == 0 && !request.AllowEmptyDatabases)
                    {
                        throw new InvalidOperationException($"Не найдено баз данных HB_* на экземпляре LocalDB «{LocalDbInstance.NormalizeInstance(request.Instance)}».");
                    }

                    var nowLocal = request.Now ?? DateTimeOffset.Now;
                    var manifest = new BackupManifest
                    {
                        SchemaVersion = BackupArchive.CurrentSchemaVersion,
                        ProductVersion = string.IsNullOrWhiteSpace(request.ProductVersion) ? "3.0" : request.ProductVersion!,
                        CreatedAtUtc = nowLocal.ToUniversalTime(),
                        Scope = scope,
                        MachineName = Environment.MachineName,
                        SourceDataRoot = request.DataDirectory,
                        SecretsIncluded = request.IncludeSecrets
                    };

                    var databasesDirectory = Path.Combine(staging, "databases");
                    Directory.CreateDirectory(databasesDirectory);
                    foreach (var database in databases)
                    {
                        log?.Invoke("backup database: " + database);
                        var relative = "databases/" + database + ".bak";
                        var file = Path.Combine(databasesDirectory, database + ".bak");
                        SqlDatabaseBackup.BackupDatabase(masterConnectionString, database, file);
                        SqlDatabaseBackup.VerifyBackup(masterConnectionString, file);
                        manifest.Databases.Add(new BackupManifestDatabase
                        {
                            Name = database,
                            BackupFile = relative,
                            SizeBytes = new FileInfo(file).Length,
                            Sha256 = BackupArchive.Sha256File(file)
                        });
                    }

                    if (!string.IsNullOrWhiteSpace(request.InstallationJsonPath) && File.Exists(request.InstallationJsonPath))
                    {
                        AddStagedFile(request.InstallationJsonPath!, staging, "config/installation.json", manifest);
                    }

                    if (!string.IsNullOrWhiteSpace(request.ServerConfigPath) && File.Exists(request.ServerConfigPath))
                    {
                        var target = Path.Combine(staging, "config", "appsettings.Production.json");
                        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                        var content = request.IncludeSecrets
                            ? File.ReadAllText(request.ServerConfigPath!)
                            : BackupArchive.SanitizeServerConfig(File.ReadAllText(request.ServerConfigPath!));
                        File.WriteAllText(target, content, new UTF8Encoding(false));
                        manifest.Files.Add(new BackupManifestFile
                        {
                            RelativePath = "config/appsettings.Production.json",
                            SizeBytes = new FileInfo(target).Length,
                            Sha256 = BackupArchive.Sha256File(target)
                        });
                    }

                    if (request.IncludeLogs
                        && !string.IsNullOrWhiteSpace(request.LogsDirectory)
                        && Directory.Exists(request.LogsDirectory))
                    {
                        foreach (var source in Directory.EnumerateFiles(request.LogsDirectory!, "*", SearchOption.TopDirectoryOnly))
                        {
                            var name = Path.GetFileName(source);
                            AddStagedFile(source, staging, "logs/" + name, manifest);
                        }
                    }

                    var manifestBytes = Encoding.UTF8.GetBytes(BackupArchive.SerializeManifest(manifest));
                    using (var zip = ZipFile.Open(tempZip, ZipArchiveMode.Create))
                    {
                        var manifestEntry = zip.CreateEntry(BackupArchive.ManifestEntryName, CompressionLevel.Optimal);
                        using (var stream = manifestEntry.Open())
                        {
                            stream.Write(manifestBytes, 0, manifestBytes.Length);
                        }

                        foreach (var file in Directory.EnumerateFiles(staging, "*", SearchOption.AllDirectories))
                        {
                            var relative = Path.GetRelativePath(staging, file).Replace(Path.DirectorySeparatorChar, '/');
                            var entry = zip.CreateEntry(relative, CompressionLevel.Optimal);
                            using var target = entry.Open();
                            using var source = File.OpenRead(file);
                            source.CopyTo(target);
                        }
                    }

                    var archivePath = Path.Combine(backupDirectory, BackupPaths.ArchiveFileName(scope, nowLocal));
                    File.Move(tempZip, archivePath, overwrite: true);
                    log?.Invoke("archive: " + archivePath);

                    var warnings = BackupRetention.Apply(backupDirectory, BackupPaths.ArchivePrefix(scope), request.Keep);
                    foreach (var warning in warnings)
                    {
                        log?.Invoke("warning: " + warning);
                    }

                    return new BackupResult
                    {
                        ArchivePath = archivePath,
                        Scope = scope,
                        Databases = databases,
                        SizeBytes = new FileInfo(archivePath).Length,
                        CreatedAtUtc = manifest.CreatedAtUtc,
                        Warnings = warnings
                    };
                }
                finally
                {
                    TryDeleteFile(tempZip);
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

        public static void VerifyArchive(string archivePath, string? instance = null)
        {
            if (string.IsNullOrWhiteSpace(instance))
            {
                BackupArchive.Verify(archivePath);
                return;
            }

            var staging = Path.Combine(Path.GetTempPath(), "SARAFF", "HB", "verify-" + Guid.NewGuid().ToString("N"));
            try
            {
                var manifest = BackupArchive.Extract(archivePath, staging);
                if (manifest.Databases.Count == 0)
                {
                    return;
                }

                LocalDbInstance.EnsureStarted(instance!);
                var masterConnectionString = LocalDbInstance.MasterConnectionString(instance!);
                foreach (var database in manifest.Databases)
                {
                    var backupFile = BackupArchive.ResolveSafePath(staging, database.BackupFile);
                    SqlDatabaseBackup.VerifyBackup(masterConnectionString, backupFile);
                }
            }
            finally
            {
                TryDeleteDirectory(staging);
            }
        }

        private static void AddStagedFile(
            string sourcePath,
            string stagingDirectory,
            string relativePath,
            BackupManifest manifest)
        {
            var target = BackupArchive.ResolveSafePath(stagingDirectory, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(sourcePath, target, overwrite: true);
            manifest.Files.Add(new BackupManifestFile
            {
                RelativePath = relativePath,
                SizeBytes = new FileInfo(target).Length,
                Sha256 = BackupArchive.Sha256File(target)
            });
        }

        private static void TryDeleteFile(string path)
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
