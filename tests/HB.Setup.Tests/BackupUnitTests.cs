using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using HB.Backup;
using Xunit;

namespace HB.Setup.Tests
{
    public sealed class BackupUnitTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "hb-backup-tests-" + Guid.NewGuid().ToString("N"));

        public BackupUnitTests()
        {
            Directory.CreateDirectory(_root);
        }

        public void Dispose()
        {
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
        public void Schedule_ParsesTime_NextRun_AndCatchUp()
        {
            Assert.True(BackupSchedule.TryParseDailyTime("02:30", out var time));
            Assert.Equal(new TimeSpan(2, 30, 0), time);
            Assert.False(BackupSchedule.TryParseDailyTime("24:00", out _));
            Assert.False(BackupSchedule.TryParseDailyTime("bad", out _));
            Assert.Equal("02:00", BackupSchedule.NormalizeDailyTime("bad"));
            Assert.Equal("23:59", BackupSchedule.NormalizeDailyTime("23:59"));

            var now = new DateTimeOffset(2026, 12, 25, 1, 0, 0, TimeSpan.FromHours(3));
            var next = BackupSchedule.NextRun(now, new TimeSpan(2, 0, 0));
            Assert.Equal(new DateTimeOffset(2026, 12, 25, 2, 0, 0, TimeSpan.FromHours(3)), next);

            var after = new DateTimeOffset(2026, 12, 25, 3, 0, 0, TimeSpan.FromHours(3));
            Assert.Equal(new DateTimeOffset(2026, 12, 26, 2, 0, 0, TimeSpan.FromHours(3)), BackupSchedule.NextRun(after, new TimeSpan(2, 0, 0)));

            Assert.True(BackupSchedule.ShouldCatchUp(now, null));
            Assert.False(BackupSchedule.ShouldCatchUp(now, now.AddHours(-5)));
            Assert.True(BackupSchedule.ShouldCatchUp(now, now.AddHours(-25)));
        }

        [Fact]
        public void Archive_ManifestRoundTrip_AndChecksumVerification()
        {
            var archivePath = Path.Combine(_root, "sample.zip");
            var payload = Encoding.UTF8.GetBytes("database-backup");
            var manifest = new BackupManifest
            {
                SchemaVersion = BackupArchive.CurrentSchemaVersion,
                ProductVersion = "3.0",
                CreatedAtUtc = new DateTimeOffset(2026, 12, 25, 0, 0, 0, TimeSpan.Zero),
                Scope = "service",
                MachineName = "TEST",
                SourceDataRoot = @"C:\ProgramData\SARAFF\HB 3.0\Data\Service",
                Databases = new List<BackupManifestDatabase>
                {
                    new() { Name = "HB_Primary_System", BackupFile = "databases/HB_Primary_System.bak", SizeBytes = payload.Length, Sha256 = BackupArchive.Sha256Bytes(payload) }
                }
            };

            using (var zip = ZipFile.Open(archivePath, ZipArchiveMode.Create))
            {
                var manifestEntry = zip.CreateEntry(BackupArchive.ManifestEntryName);
                using (var stream = manifestEntry.Open())
                {
                    var bytes = Encoding.UTF8.GetBytes(BackupArchive.SerializeManifest(manifest));
                    stream.Write(bytes, 0, bytes.Length);
                }

                var dbEntry = zip.CreateEntry("databases/HB_Primary_System.bak");
                using (var stream = dbEntry.Open())
                {
                    stream.Write(payload, 0, payload.Length);
                }
            }

            BackupArchive.Verify(archivePath);
            var parsed = BackupArchive.ReadManifest(archivePath);
            Assert.Equal("service", parsed.Scope);
            Assert.Single(parsed.Databases);
            Assert.Equal("HB_Primary_System", parsed.Databases[0].Name);

            var tamperedPath = Path.Combine(_root, "tampered.zip");
            using (var zip = ZipFile.Open(tamperedPath, ZipArchiveMode.Create))
            {
                var manifestEntry = zip.CreateEntry(BackupArchive.ManifestEntryName);
                using (var stream = manifestEntry.Open())
                {
                    var bytes = Encoding.UTF8.GetBytes(BackupArchive.SerializeManifest(manifest));
                    stream.Write(bytes, 0, bytes.Length);
                }

                var dbEntry = zip.CreateEntry("databases/HB_Primary_System.bak");
                using (var stream = dbEntry.Open())
                {
                    var bad = Encoding.UTF8.GetBytes("database-backup-tampered");
                    stream.Write(bad, 0, bad.Length);
                }
            }

            Assert.Throws<InvalidOperationException>(() => BackupArchive.Verify(tamperedPath));
        }

        [Fact]
        public void Archive_RejectsUnsafeEntries()
        {
            var archivePath = Path.Combine(_root, "unsafe.zip");
            using (var zip = ZipFile.Open(archivePath, ZipArchiveMode.Create))
            {
                var entry = zip.CreateEntry("../evil.txt");
                using var stream = entry.Open();
                stream.WriteByte(1);
            }

            Assert.Throws<InvalidOperationException>(() => BackupArchive.Verify(archivePath));
        }

        [Fact]
        public void Retention_KeepsLatestAndIgnoresForeignFiles()
        {
            var directory = Path.Combine(_root, "backups");
            Directory.CreateDirectory(directory);
            var prefix = BackupPaths.ArchivePrefix("service");
            var names = new[]
            {
                prefix + "20260101-020000.zip",
                prefix + "20260102-020000.zip",
                prefix + "20260103-020000.zip"
            };
            foreach (var name in names)
            {
                File.WriteAllText(Path.Combine(directory, name), "zip");
            }

            var foreign = Path.Combine(directory, "manual.zip");
            File.WriteAllText(foreign, "keep");
            var userArchive = Path.Combine(directory, BackupPaths.ArchivePrefix("user-S-1-5-21") + "20260101-020000.zip");
            File.WriteAllText(userArchive, "keep");

            var warnings = BackupRetention.Apply(directory, prefix, keep: 2);

            Assert.Empty(warnings);
            Assert.False(File.Exists(Path.Combine(directory, names[0])));
            Assert.True(File.Exists(Path.Combine(directory, names[1])));
            Assert.True(File.Exists(Path.Combine(directory, names[2])));
            Assert.True(File.Exists(foreign));
            Assert.True(File.Exists(userArchive));
            var latest = BackupRetention.FindLatestLocal(directory, "service");
            Assert.NotNull(latest);
            Assert.Equal(new DateTime(2026, 1, 3, 2, 0, 0), latest.Value.DateTime);
        }

        [Fact]
        public void Archive_RejectsInvalidDatabaseAndUnexpectedEntries()
        {
            var payload = Encoding.UTF8.GetBytes("database-backup");
            var archivePath = Path.Combine(_root, "extra.zip");
            var manifest = new BackupManifest
            {
                SchemaVersion = BackupArchive.CurrentSchemaVersion,
                Databases = new List<BackupManifestDatabase>
                {
                    new() { Name = "HB_Primary_System", BackupFile = "databases/HB_Primary_System.bak", SizeBytes = payload.Length, Sha256 = BackupArchive.Sha256Bytes(payload) }
                }
            };

            using (var zip = ZipFile.Open(archivePath, ZipArchiveMode.Create))
            {
                AddEntry(zip, BackupArchive.ManifestEntryName, Encoding.UTF8.GetBytes(BackupArchive.SerializeManifest(manifest)));
                AddEntry(zip, "databases/HB_Primary_System.bak", payload);
                AddEntry(zip, "logs/unexpected.txt", Encoding.UTF8.GetBytes("extra"));
            }

            Assert.Throws<InvalidOperationException>(() => BackupArchive.Verify(archivePath));
            Assert.Throws<InvalidOperationException>(() => BackupArchive.Extract(archivePath, Path.Combine(_root, "extract-extra")));

            var invalidName = new BackupManifest
            {
                SchemaVersion = BackupArchive.CurrentSchemaVersion,
                Databases = new List<BackupManifestDatabase>
                {
                    new() { Name = "OtherDatabase", BackupFile = "databases/OtherDatabase.bak", SizeBytes = payload.Length, Sha256 = BackupArchive.Sha256Bytes(payload) }
                }
            };
            var invalidPath = Path.Combine(_root, "invalid-name.zip");
            using (var zip = ZipFile.Open(invalidPath, ZipArchiveMode.Create))
            {
                AddEntry(zip, BackupArchive.ManifestEntryName, Encoding.UTF8.GetBytes(BackupArchive.SerializeManifest(invalidName)));
                AddEntry(zip, "databases/OtherDatabase.bak", payload);
            }

            Assert.Throws<InvalidOperationException>(() => BackupArchive.Verify(invalidPath));
            Assert.Throws<InvalidOperationException>(() => BackupArchive.Extract(invalidPath, Path.Combine(_root, "extract-invalid")));
        }

        [Fact]
        public void BackupPaths_BuildsPerUserSubdirectory()
        {
            var root = Path.Combine(_root, "Backups");
            Assert.Equal(
                Path.Combine(Path.GetFullPath(root), "users", "S-1-5-21-test"),
                BackupPaths.UserBackupDirectory(root, "S-1-5-21-test"));
            Assert.Equal(
                Path.Combine(Path.GetFullPath(root), "users", "unknown"),
                BackupPaths.UserBackupDirectory(root, null));
        }

        [Fact]
        public void BackupPaths_RejectsDirectoryInsideDataRoot()
        {
            var dataRoot = Path.Combine(_root, "ProgramData");
            var inside = Path.Combine(dataRoot, "Backups");
            var nested = Path.Combine(dataRoot, "Data", "Users");
            var outside = Path.Combine(_root, "Backups");

            Assert.Throws<InvalidOperationException>(() => BackupPaths.ValidateBackupDirectory(inside, dataRoot));
            Assert.Throws<InvalidOperationException>(() => BackupPaths.ValidateBackupDirectory(nested, dataRoot));
            Assert.Throws<InvalidOperationException>(() => BackupPaths.ValidateBackupDirectory(dataRoot, dataRoot));
            BackupPaths.ValidateBackupDirectory(outside, dataRoot);
            BackupPaths.ValidateBackupDirectory(Path.Combine(_root, "ProgramDataOther"), dataRoot);
        }

        [Fact]
        public void SanitizeServerConfig_RemovesJwtKey()
        {
            var sanitized = BackupArchive.SanitizeServerConfig("""
            {
              "Jwt": { "Key": "secret-key", "AccessTokenLifetime": "00:15:00" },
              "Cors": { "AllowAnyOrigin": true }
            }
            """);

            var node = JsonNode.Parse(sanitized)!.AsObject();
            Assert.Null(node["Jwt"]!["Key"]);
            Assert.Equal("00:15:00", node["Jwt"]!["AccessTokenLifetime"]!.GetValue<string>());
            Assert.True(node["Cors"]!["AllowAnyOrigin"]!.GetValue<bool>());
            Assert.DoesNotContain("secret-key", sanitized);

            var lowerCase = BackupArchive.SanitizeServerConfig("""
            {
              "jwt": { "key": "lower-secret", "refreshToken": "refresh-secret" },
              "nested": { "Password": "pwd-secret", "Name": "keep" }
            }
            """);
            var lowerNode = JsonNode.Parse(lowerCase)!.AsObject();
            Assert.Null(lowerNode["jwt"]!["key"]);
            Assert.Null(lowerNode["jwt"]!["refreshToken"]);
            Assert.Null(lowerNode["nested"]!["Password"]);
            Assert.Equal("keep", lowerNode["nested"]!["Name"]!.GetValue<string>());
            Assert.DoesNotContain("lower-secret", lowerCase);
            Assert.DoesNotContain("refresh-secret", lowerCase);
            Assert.DoesNotContain("pwd-secret", lowerCase);
        }

        [Fact]
        public void ConfigureBackup_WritesSettings_AndPreservesExisting()
        {
            var dataRoot = Path.Combine(_root, "AppData");
            Directory.CreateDirectory(dataRoot);
            var installation = Path.Combine(dataRoot, "installation.json");
            File.WriteAllText(installation, """
            {
              "transport": "inproc",
              "database": { "instance": "(localdb)\\MSSQLLocalDB", "dataDirectory": "C:\\Data\\Users" }
            }
            """);
            var serverConfig = Path.Combine(dataRoot, "Server", "appsettings.Production.json");
            Directory.CreateDirectory(Path.GetDirectoryName(serverConfig)!);
            File.WriteAllText(serverConfig, """{"Jwt":{"Key":"keep"},"Cors":{"AllowAnyOrigin":true}}""");
            var backupDir = Path.Combine(_root, "Backups");

            var code = SetupOperations.ConfigureBackup(
                installation,
                serverConfig,
                backupDir,
                "03:30",
                7,
                enabled: true,
                includeSecrets: false,
                includeLogs: false,
                preserveExisting: false);

            Assert.Equal(0, code);
            Assert.True(Directory.Exists(backupDir));
            Assert.True(Directory.Exists(Path.Combine(backupDir, BackupPaths.UsersSubdirectoryName)));
            var install = JsonNode.Parse(File.ReadAllText(installation))!.AsObject();
            Assert.True(install["backup"]!["enabled"]!.GetValue<bool>());
            Assert.Equal(Path.GetFullPath(backupDir), install["backup"]!["directory"]!.GetValue<string>());
            Assert.Equal("03:30", install["backup"]!["dailyTime"]!.GetValue<string>());
            Assert.Equal(7, install["backup"]!["keep"]!.GetValue<int>());
            var server = JsonNode.Parse(File.ReadAllText(serverConfig))!.AsObject();
            Assert.Equal("keep", server["Jwt"]!["Key"]!.GetValue<string>());
            Assert.Equal("03:30", server["Backup"]!["DailyTime"]!.GetValue<string>());
            Assert.Equal(7, server["Backup"]!["Keep"]!.GetValue<int>());
            Assert.Equal(Path.GetFullPath(backupDir), server["Backup"]!["Directory"]!.GetValue<string>());

            SetupOperations.ConfigureBackup(
                installation,
                serverConfig,
                string.Empty,
                "09:00",
                3,
                enabled: false,
                includeSecrets: true,
                includeLogs: true,
                preserveExisting: true);

            var preserved = JsonNode.Parse(File.ReadAllText(installation))!.AsObject();
            Assert.Equal("03:30", preserved["backup"]!["dailyTime"]!.GetValue<string>());
            Assert.Equal(7, preserved["backup"]!["keep"]!.GetValue<int>());
            Assert.True(preserved["backup"]!["enabled"]!.GetValue<bool>());
            var preservedServer = JsonNode.Parse(File.ReadAllText(serverConfig))!.AsObject();
            Assert.Equal("03:30", preservedServer["Backup"]!["DailyTime"]!.GetValue<string>());
            Assert.Equal(7, preservedServer["Backup"]!["Keep"]!.GetValue<int>());
            Assert.Equal(Path.GetFullPath(backupDir), preservedServer["Backup"]!["Directory"]!.GetValue<string>());

            SetupOperations.Configure(dataRoot, "inproc", "localhost", 5000, 8080, includeServer: true, includeWeb: false, installation, serverConfig, webDir: null, userSid: "S-1", preserveExisting: true);
            var afterConfigure = JsonNode.Parse(File.ReadAllText(installation))!.AsObject();
            Assert.Equal("03:30", afterConfigure["backup"]!["dailyTime"]!.GetValue<string>());
            var serverAfterConfigure = JsonNode.Parse(File.ReadAllText(serverConfig))!.AsObject();
            Assert.Equal("03:30", serverAfterConfigure["Backup"]!["DailyTime"]!.GetValue<string>());
            Assert.Equal("keep", serverAfterConfigure["Jwt"]!["Key"]!.GetValue<string>());
        }

        [Fact]
        public void ConfigureBackup_NormalizesTrailingSeparatorDotSegment_AndKeepsOwnerAccess()
        {
            var dataRoot = Path.Combine(_root, "AppData");
            Directory.CreateDirectory(dataRoot);
            var installation = Path.Combine(dataRoot, "installation.json");
            File.WriteAllText(installation, "{}");
            var backupDir = Path.Combine(_root, "Backups");
            Directory.CreateDirectory(backupDir);
            var msiStyleDirectory = backupDir + Path.DirectorySeparatorChar + ".";

            var code = SetupOperations.ConfigureBackup(
                installation,
                null,
                msiStyleDirectory,
                "02:00",
                14,
                enabled: true,
                includeSecrets: null,
                includeLogs: null,
                preserveExisting: false,
                userSid: SetupOperations.CurrentUserSid());

            Assert.Equal(0, code);
            var install = JsonNode.Parse(File.ReadAllText(installation))!.AsObject();
            Assert.Equal(Path.GetFullPath(backupDir), install["backup"]!["directory"]!.GetValue<string>());
            Assert.True(Directory.Exists(Path.Combine(backupDir, BackupPaths.UsersSubdirectoryName)));

            var probe = Path.Combine(backupDir, "owner-probe.tmp");
            File.WriteAllText(probe, "ok");
            Assert.True(File.Exists(probe));

            code = SetupOperations.ConfigureBackup(
                installation,
                null,
                backupDir + Path.DirectorySeparatorChar,
                "03:00",
                7,
                enabled: true,
                includeSecrets: null,
                includeLogs: null,
                preserveExisting: false,
                userSid: SetupOperations.CurrentUserSid());

            Assert.Equal(0, code);
            var updated = JsonNode.Parse(File.ReadAllText(installation))!.AsObject();
            Assert.Equal(Path.GetFullPath(backupDir), updated["backup"]!["directory"]!.GetValue<string>());
            Assert.Equal("03:00", updated["backup"]!["dailyTime"]!.GetValue<string>());
        }

        [Fact]
        public void ConfigureBackup_RejectsInvalidInput()
        {
            var dataRoot = Path.Combine(_root, "AppData");
            Directory.CreateDirectory(dataRoot);
            var installation = Path.Combine(dataRoot, "installation.json");
            File.WriteAllText(installation, "{}");

            Assert.Throws<InvalidOperationException>(() =>
                SetupOperations.ConfigureBackup(installation, null, Path.Combine(dataRoot, "Backups"), "02:00", 14, true, null, null, false));
            Assert.Throws<InvalidOperationException>(() =>
                SetupOperations.ConfigureBackup(installation, null, Path.Combine(_root, "Backups"), "25:00", 14, true, null, null, false));
            Assert.Throws<InvalidOperationException>(() =>
                SetupOperations.ConfigureBackup(installation, null, Path.Combine(_root, "Backups"), "02:00", 0, true, null, null, false));
            Assert.Throws<InvalidOperationException>(() =>
                SetupOperations.ConfigureBackup(installation, null, string.Empty, "02:00", 14, true, null, null, false));
        }

        [Fact]
        public void ConfigureBackup_PreserveExistingWithoutBackup_IsNoOp()
        {
            var dataRoot = Path.Combine(_root, "AppData");
            Directory.CreateDirectory(dataRoot);
            var installation = Path.Combine(dataRoot, "installation.json");
            File.WriteAllText(installation, """{"transport":"inproc"}""");

            var code = SetupOperations.ConfigureBackup(
                installation,
                null,
                string.Empty,
                "02:00",
                14,
                enabled: true,
                includeSecrets: null,
                includeLogs: null,
                preserveExisting: true);

            Assert.Equal(0, code);
            var install = JsonNode.Parse(File.ReadAllText(installation))!.AsObject();
            Assert.Null(install["backup"]);
        }

        [Fact]
        public void ConfigureBackup_PreserveExistingBlankDirectory_UpdatesServerConfigOnly()
        {
            var dataRoot = Path.Combine(_root, "AppData");
            Directory.CreateDirectory(dataRoot);
            var installation = Path.Combine(dataRoot, "installation.json");
            File.WriteAllText(installation, """
            {
              "backup": { "enabled": true, "directory": "D:\\Backups", "dailyTime": "03:30", "keep": 7 }
            }
            """);
            var serverConfig = Path.Combine(dataRoot, "Server", "appsettings.Production.json");
            Directory.CreateDirectory(Path.GetDirectoryName(serverConfig)!);
            File.WriteAllText(serverConfig, """{"Jwt":{"Key":"keep"}}""");

            var code = SetupOperations.ConfigureBackup(
                installation,
                serverConfig,
                string.Empty,
                "09:00",
                3,
                enabled: false,
                includeSecrets: true,
                includeLogs: true,
                preserveExisting: true);

            Assert.Equal(0, code);
            var install = JsonNode.Parse(File.ReadAllText(installation))!.AsObject();
            Assert.Equal("03:30", install["backup"]!["dailyTime"]!.GetValue<string>());
            Assert.Equal(7, install["backup"]!["keep"]!.GetValue<int>());
            var server = JsonNode.Parse(File.ReadAllText(serverConfig))!.AsObject();
            Assert.Equal("keep", server["Jwt"]!["Key"]!.GetValue<string>());
            Assert.Equal("03:30", server["Backup"]!["DailyTime"]!.GetValue<string>());
            Assert.Equal(7, server["Backup"]!["Keep"]!.GetValue<int>());
            Assert.Equal(@"D:\Backups", server["Backup"]!["Directory"]!.GetValue<string>());
        }

        private static void AddEntry(ZipArchive zip, string name, byte[] bytes)
        {
            var entry = zip.CreateEntry(name);
            using var stream = entry.Open();
            stream.Write(bytes, 0, bytes.Length);
        }
    }
}
