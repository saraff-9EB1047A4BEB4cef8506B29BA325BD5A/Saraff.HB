using Xunit;

namespace HB.Client.Tree.Tests
{
    public sealed class InstallationSettingsTests
    {
        private static string NewTempPath(string name)
            => Path.Combine(Path.GetTempPath(), "hb-install-settings-" + Guid.NewGuid().ToString("N"), name);

        [Fact]
        public void Load_MissingFile_ReturnsDefaults()
        {
            var service = new InstallationSettingsService(NewTempPath("installation.json"));
            var settings = service.Load();

            Assert.Equal("inproc", settings.Transport);
            Assert.Equal("localhost", settings.Server.Host);
            Assert.Equal(5000, settings.Server.Port);
            Assert.Equal("http://localhost:5000", settings.Server.ResolveUrl());
            Assert.Equal("HB_Primary_System", settings.Database.SystemDatabase);
            Assert.Null(settings.Database.DataDirectory);
        }

        [Fact]
        public void Load_BrokenFile_ReturnsDefaults()
        {
            var path = NewTempPath("installation.json");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "{broken");

            var settings = new InstallationSettingsService(path).Load();

            Assert.Equal("inproc", settings.Transport);
            Assert.Equal(5000, settings.Server.Port);
        }

        [Fact]
        public void Load_ReadsTransportServerAndDatabase()
        {
            var path = NewTempPath("installation.json");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, """
            {
              "transport": "http",
              "server": { "host": "hb-host", "port": 6123, "url": "http://hb-host:6123/" },
              "database": {
                "instance": "(localdb)\\HBTest",
                "master": "Server=(localdb)\\HBTest;Integrated Security=true;TrustServerCertificate=true",
                "systemDatabase": "SYS_DB",
                "tenantDatabase": "TENANT_DB",
                "tablespace": "work",
                "dataDirectory": "C:\\ProgramData\\SARAFF\\HB 3.0\\Data\\Users"
              }
            }
            """);

            var settings = new InstallationSettingsService(path).Load();

            Assert.Equal("http", settings.Transport);
            Assert.Equal("hb-host", settings.Server.Host);
            Assert.Equal(6123, settings.Server.Port);
            Assert.Equal("http://hb-host:6123", settings.Server.ResolveUrl());
            Assert.Equal("SYS_DB", settings.Database.SystemDatabase);
            Assert.Equal("TENANT_DB", settings.Database.TenantDatabase);
            Assert.Equal("work", settings.Database.Tablespace);
            Assert.Equal("C:\\ProgramData\\SARAFF\\HB 3.0\\Data\\Users", settings.Database.DataDirectory);
        }

        [Fact]
        public void Load_InvalidTransportAndPort_FallBackToDefaults()
        {
            var path = NewTempPath("installation.json");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, """
            {
              "transport": "ftp",
              "server": { "host": "", "port": 70000 },
              "database": { "systemDatabase": "" }
            }
            """);

            var settings = new InstallationSettingsService(path).Load();

            Assert.Equal("inproc", settings.Transport);
            Assert.Equal("localhost", settings.Server.Host);
            Assert.Equal(5000, settings.Server.Port);
            Assert.Equal("HB_Primary_System", settings.Database.SystemDatabase);
        }

        [Fact]
        public void Resolve_AppendsUserSidToConfiguredDataDirectory()
        {
            var root = Path.Combine(Path.GetTempPath(), "hb-program-data-root");
            var settings = new InstallationSettings
            {
                Database = new DatabaseSettings { DataDirectory = root }
            };

            var effective = InstallationSettingsService.Resolve(settings, new ClientOverrides(), "S-1-5-21-1000");

            Assert.Equal(Path.Combine(root, "S-1-5-21-1000"), effective.DataDirectory);
        }

        [Fact]
        public void Resolve_CliOverridesBeatSettings()
        {
            var root = Path.Combine(Path.GetTempPath(), "hb-config-root");
            var settings = new InstallationSettings
            {
                Transport = "inproc",
                Server = new ServerSettings { Host = "config-host", Port = 5000 },
                Database = new DatabaseSettings
                {
                    Master = "config-master",
                    SystemDatabase = "CONFIG_SYSTEM",
                    TenantDatabase = "CONFIG_TENANT",
                    Tablespace = "config_ts",
                    DataDirectory = root
                }
            };
            var overrides = new ClientOverrides
            {
                Transport = "http",
                ServerUrl = "http://cli-host:7000/",
                Master = "cli-master",
                SystemDatabase = "CLI_SYSTEM",
                TenantDatabase = "CLI_TENANT",
                Tablespace = "cli_ts",
                DataDirectory = "C:\\cli-data"
            };

            var effective = InstallationSettingsService.Resolve(settings, overrides, "S-1-5-21-1000");

            Assert.Equal("http", effective.Transport);
            Assert.Equal("http://cli-host:7000", effective.ServerUrl);
            Assert.Equal("cli-master", effective.Master);
            Assert.Equal("CLI_SYSTEM", effective.SystemDatabase);
            Assert.Equal("CLI_TENANT", effective.TenantDatabase);
            Assert.Equal("cli_ts", effective.Tablespace);
            Assert.Equal("C:\\cli-data", effective.DataDirectory);
        }

        [Fact]
        public void Resolve_WithoutConfig_UsesLegacyTempDirectory()
        {
            var effective = InstallationSettingsService.Resolve(new InstallationSettings(), new ClientOverrides());

            Assert.Equal("inproc", effective.Transport);
            Assert.Equal(InstallationSettingsService.DefaultDataDirectory, effective.DataDirectory);
        }

        [Fact]
        public void Resolve_HttpConfig_BuildsUrlFromHostAndPort()
        {
            var settings = new InstallationSettings
            {
                Transport = "http",
                Server = new ServerSettings { Host = "localhost", Port = 6001, Url = null }
            };

            var effective = InstallationSettingsService.Resolve(settings, new ClientOverrides());

            Assert.Equal("http", effective.Transport);
            Assert.Equal("http://localhost:6001", effective.ServerUrl);
        }

        [Fact]
        public void Load_ReadsBackupSettings()
        {
            var path = NewTempPath("installation.json");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, """
            {
              "transport": "inproc",
              "backup": {
                "enabled": true,
                "directory": "D:\\Backups\\SARAFF\\HB 3.0",
                "dailyTime": "03:15",
                "keep": 7,
                "includeSecrets": false,
                "includeLogs": true
              }
            }
            """);

            var settings = new InstallationSettingsService(path).Load();

            Assert.True(settings.Backup.IsConfigured);
            Assert.Equal("D:\\Backups\\SARAFF\\HB 3.0", settings.Backup.Directory);
            Assert.Equal("03:15", settings.Backup.DailyTime);
            Assert.Equal(7, settings.Backup.Keep);
            Assert.False(settings.Backup.IncludeSecrets);
            Assert.True(settings.Backup.IncludeLogs);
        }

        [Fact]
        public void Load_InvalidBackupSettings_FallBackToDefaults()
        {
            var path = NewTempPath("installation.json");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, """
            {
              "backup": { "dailyTime": "bad", "keep": 0 }
            }
            """);

            var settings = new InstallationSettingsService(path).Load();

            Assert.False(settings.Backup.IsConfigured);
            Assert.Equal("02:00", settings.Backup.DailyTime);
            Assert.Equal(14, settings.Backup.Keep);
        }
    }
}
