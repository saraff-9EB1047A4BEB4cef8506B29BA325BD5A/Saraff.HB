using System.Text.Json.Nodes;
using HB.Backup;
using HB.Infrastructure.Data.Migration;
using Xunit;

namespace HB.Setup.Tests
{
    public sealed class BackupIntegrationTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "hb-backup-it-" + Guid.NewGuid().ToString("N"));
        private readonly string _instance = "HBBkTest" + Guid.NewGuid().ToString("N")[..8];
        private readonly string _systemDb = "HB_BkTest_System";
        private readonly string _tenantDb = "HB_BkTest_Work";
        private readonly string _appRoot;
        private readonly string _dataDir;
        private readonly string _backupDir;

        public BackupIntegrationTests()
        {
            _appRoot = Path.Combine(_root, "ProgramData");
            _dataDir = Path.Combine(_appRoot, "Data", "Service");
            _backupDir = Path.Combine(_root, "Backups");
            Directory.CreateDirectory(_dataDir);
            Directory.CreateDirectory(_backupDir);
        }

        public void Dispose()
        {
            try
            {
                if (LocalDb.InstanceExists(_instance))
                {
                    LocalDb.StopAndDelete(_instance);
                }
            }
            catch
            {
            }

            try
            {
                if (Directory.Exists(_root))
                {
                    Directory.Delete(_root, recursive: true);
                }
            }
            catch
            {
            }
        }

        [Fact]
        public void Backup_VerifyAndRestore_RoundTrip()
        {
            LocalDb.EnsureStarted(_instance);
            var master = LocalDb.MasterConnectionString(_instance);
            new SystemDbInitializer(master, _systemDb, Path.Combine(_dataDir, _systemDb + ".mdf"), Path.Combine(_dataDir, _systemDb + "_log.ldf")).Initialize();
            new DbMigrator(master, _tenantDb, Path.Combine(_dataDir, _tenantDb + ".mdf"), Path.Combine(_dataDir, _tenantDb + "_log.ldf")).Migrate();

            var installationPath = Path.Combine(_appRoot, "installation.json");
            File.WriteAllText(installationPath, """{"transport":"inproc","backup":{"directory":"C:\\Backups","keep":14}}""");

            var firstNow = new DateTimeOffset(2026, 12, 25, 2, 0, 0, TimeSpan.FromHours(3));
            var request = new BackupRequest
            {
                Scope = BackupPaths.ScopeUser("S-1-5-21-test"),
                Instance = _instance,
                DataDirectory = _dataDir,
                DataRoot = _appRoot,
                BackupDirectory = _backupDir,
                Keep = 1,
                InstallationJsonPath = installationPath,
                ProductVersion = "3.0",
                Now = firstNow
            };

            var first = BackupService.Create(request);
            Assert.True(File.Exists(first.ArchivePath));
            Assert.Contains(_systemDb, first.Databases);
            Assert.Contains(_tenantDb, first.Databases);
            Assert.Empty(first.Warnings);

            BackupService.VerifyArchive(first.ArchivePath, _instance);
            var manifest = BackupArchive.ReadManifest(first.ArchivePath);
            Assert.Equal(2, manifest.Databases.Count);
            Assert.Single(manifest.Files);
            Assert.Equal("config/installation.json", manifest.Files[0].RelativePath);

            var second = BackupService.Create(new BackupRequest
            {
                Scope = request.Scope,
                Instance = _instance,
                DataDirectory = _dataDir,
                DataRoot = _appRoot,
                BackupDirectory = _backupDir,
                Keep = 1,
                InstallationJsonPath = installationPath,
                ProductVersion = "3.0",
                Now = firstNow.AddMinutes(5)
            });
            Assert.False(File.Exists(first.ArchivePath));
            Assert.True(File.Exists(second.ArchivePath));

            var restoreDataDir = Path.Combine(_appRoot, "Data", "Restored");
            File.WriteAllText(installationPath, """{"transport":"http"}""");
            var restore = RestoreService.Restore(new RestoreRequest
            {
                ArchivePath = second.ArchivePath,
                Scope = request.Scope,
                Instance = _instance,
                DataDirectory = restoreDataDir,
                DataRoot = _appRoot,
                InstallationJsonPath = installationPath,
                SafetyBackupDirectory = _backupDir,
                Now = firstNow.AddMinutes(10)
            });

            Assert.Contains(_systemDb, restore.RestoredDatabases);
            Assert.Contains(_tenantDb, restore.RestoredDatabases);
            Assert.NotNull(restore.SafetyArchivePath);
            Assert.True(File.Exists(restore.SafetyArchivePath));
            Assert.True(restore.InstallationJsonRestored);
            Assert.NotNull(restore.PreviousInstallationJsonPath);
            Assert.True(File.Exists(restore.PreviousInstallationJsonPath));
            Assert.True(LocalDb.TableExists(master, _systemDb, "Subjects"));
            Assert.True(LocalDb.TableExists(master, _tenantDb, "Accounts"));
            Assert.True(File.Exists(Path.Combine(restoreDataDir, _systemDb + ".mdf")));
            Assert.True(File.Exists(Path.Combine(restoreDataDir, _tenantDb + ".mdf")));
            var restoredInstallation = JsonNode.Parse(File.ReadAllText(installationPath))!.AsObject();
            Assert.Equal("inproc", restoredInstallation["transport"]!.GetValue<string>());

            Assert.Throws<InvalidOperationException>(() => RestoreService.Restore(new RestoreRequest
            {
                ArchivePath = second.ArchivePath,
                Scope = "user-S-1-5-21-other",
                Instance = _instance,
                DataDirectory = restoreDataDir,
                DataRoot = _appRoot,
                NoSafetyBackup = true,
                RestoreInstallationJson = false
            }));

            File.WriteAllText(installationPath, """{"transport":"http","marker":true}""");
            var kept = RestoreService.Restore(new RestoreRequest
            {
                ArchivePath = second.ArchivePath,
                Scope = request.Scope,
                Instance = _instance,
                DataDirectory = restoreDataDir,
                DataRoot = _appRoot,
                InstallationJsonPath = installationPath,
                SafetyBackupDirectory = _backupDir,
                NoSafetyBackup = true,
                RestoreInstallationJson = false,
                Now = firstNow.AddMinutes(20)
            });

            Assert.False(kept.InstallationJsonRestored);
            Assert.Null(kept.PreviousInstallationJsonPath);
            var keptInstallation = JsonNode.Parse(File.ReadAllText(installationPath))!.AsObject();
            Assert.Equal("http", keptInstallation["transport"]!.GetValue<string>());
            Assert.True(keptInstallation["marker"]!.GetValue<bool>());
        }

        [Fact]
        public void Restore_RejectsCorruptedArchive()
        {
            var badArchive = Path.Combine(_root, "bad.zip");
            File.WriteAllText(badArchive, "not a zip");

            Assert.Throws<InvalidOperationException>(() => BackupService.VerifyArchive(badArchive));
            Assert.Throws<InvalidOperationException>(() => RestoreService.Restore(new RestoreRequest
            {
                ArchivePath = badArchive,
                Scope = "user-S-1",
                Instance = _instance,
                DataDirectory = _dataDir,
                DataRoot = _appRoot,
                NoSafetyBackup = true
            }));
        }
    }
}
