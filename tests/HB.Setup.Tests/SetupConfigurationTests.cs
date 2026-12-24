using System.Text.Json.Nodes;
using Xunit;

namespace HB.Setup.Tests
{
    public sealed class SetupConfigurationTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "hb-setup-tests-" + Guid.NewGuid().ToString("N"));

        public SetupConfigurationTests()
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

        private static JsonObject ReadJson(string path) => JsonNode.Parse(File.ReadAllText(path))!.AsObject();

        [Fact]
        public void Configure_WritesInstallationAndServerConfiguration()
        {
            var dataRoot = Path.Combine(_root, "Data");
            var installation = Path.Combine(_root, "installation.json");
            var serverConfig = Path.Combine(_root, "Server", "appsettings.Production.json");

            var code = SetupOperations.Configure(
                dataRoot,
                "http",
                "hb-host",
                6123,
                8080,
                includeServer: true,
                includeWeb: false,
                installation,
                serverConfig,
                webDir: null,
                userSid: "S-1-5-21-1000");

            Assert.Equal(0, code);
            var install = ReadJson(installation);
            Assert.Equal("http", install["transport"]!.GetValue<string>());
            Assert.Equal("hb-host", install["server"]!["host"]!.GetValue<string>());
            Assert.Equal(6123, install["server"]!["port"]!.GetValue<int>());
            Assert.Equal("http://hb-host:6123", install["server"]!["url"]!.GetValue<string>());
            Assert.Equal(Path.Combine(dataRoot, "Users"), install["database"]!["dataDirectory"]!.GetValue<string>());
            Assert.True(Directory.Exists(Path.Combine(dataRoot, "Users", "S-1-5-21-1000")));

            var server = ReadJson(serverConfig);
            Assert.Contains(@"(localdb)\HomeBuhServer", server["SystemConnectionString"]!.GetValue<string>());
            Assert.Equal(Path.Combine(dataRoot, "Service"), server["DataDirectory"]!.GetValue<string>());
            Assert.Equal("http://0.0.0.0:6123", server["Server"]!["ListenUrls"]!.GetValue<string>());
            Assert.False(string.IsNullOrWhiteSpace(server["Jwt"]!["Key"]!.GetValue<string>()));
            Assert.Empty(server["Cors"]!["AllowedOrigins"]!.AsArray());
            Assert.True(server["Cors"]!["AllowAnyOrigin"]!.GetValue<bool>());
        }

        [Fact]
        public void Configure_LoopbackListenUrlAndWebOrigin()
        {
            var dataRoot = Path.Combine(_root, "Data");
            var installation = Path.Combine(_root, "installation.json");
            var serverConfig = Path.Combine(_root, "Server", "appsettings.Production.json");

            SetupOperations.Configure(dataRoot, "http", "localhost", 5000, 8080, true, true, installation, serverConfig, webDir: null, userSid: "S-1");
            var first = ReadJson(serverConfig);
            var key = first["Jwt"]!["Key"]!.GetValue<string>();
            Assert.Equal("http://0.0.0.0:5000", first["Server"]!["ListenUrls"]!.GetValue<string>());
            var origins = first["Cors"]!["AllowedOrigins"]!.AsArray();
            Assert.Contains(origins, o => o!.GetValue<string>() == "http://localhost:8080");

            SetupOperations.Configure(dataRoot, "inproc", "localhost", 5000, 8080, true, false, installation, serverConfig, webDir: null, userSid: "S-1");
            var second = ReadJson(serverConfig);
            Assert.Equal(key, second["Jwt"]!["Key"]!.GetValue<string>());
            Assert.Contains(second["Cors"]!["AllowedOrigins"]!.AsArray(), o => o!.GetValue<string>() == "http://localhost:8080");
        }

        [Fact]
        public void ConfigureWeb_WritesComposeAndAddsCorsOrigin()
        {
            var dataRoot = Path.Combine(_root, "Data");
            var installation = Path.Combine(_root, "installation.json");
            var serverConfig = Path.Combine(_root, "Server", "appsettings.Production.json");
            var webDir = Path.Combine(_root, "Web");

            SetupOperations.Configure(dataRoot, "http", "localhost", 5001, 8080, true, false, installation, serverConfig, null, "S-1");
            Assert.Empty(ReadJson(serverConfig)["Cors"]!["AllowedOrigins"]!.AsArray());

            var code = SetupOperations.ConfigureWeb(dataRoot, installation, webDir, serverConfig);

            Assert.Equal(0, code);
            var compose = File.ReadAllText(Path.Combine(webDir, "docker-compose.yml"));
            Assert.Contains("hb-web:3.0", compose);
            Assert.Contains("8080:8080", compose);
            Assert.Contains("HB_API_BASE_URL: \"\"", compose);
            Assert.Contains("HB_API_UPSTREAM: \"http://host.docker.internal:5001\"", compose);
            Assert.Contains("host.docker.internal:host-gateway", compose);
            Assert.True(File.Exists(Path.Combine(webDir, "start-web.cmd")));
            Assert.True(File.Exists(Path.Combine(webDir, "stop-web.cmd")));
            Assert.Contains(ReadJson(serverConfig)["Cors"]!["AllowedOrigins"]!.AsArray(), o => o!.GetValue<string>() == "http://localhost:8080");
            Assert.True(ReadJson(serverConfig)["Cors"]!["AllowAnyOrigin"]!.GetValue<bool>());
        }

        [Fact]
        public void ConfigureWeb_NonLoopbackHost_UsesRemoteUpstream()
        {
            var dataRoot = Path.Combine(_root, "Data");
            var installation = Path.Combine(_root, "installation.json");
            var webDir = Path.Combine(_root, "WebRemote");

            SetupOperations.Configure(dataRoot, "http", "192.168.1.50", 6123, 8081, false, true, installation, null, webDir, "S-1");

            var compose = File.ReadAllText(Path.Combine(webDir, "docker-compose.yml"));
            Assert.Contains("HB_API_BASE_URL: \"\"", compose);
            Assert.Contains("HB_API_UPSTREAM: \"http://192.168.1.50:6123\"", compose);
            Assert.Contains("8081:8080", compose);
        }

        [Fact]
        public void Configure_WithoutServer_DoesNotWriteServerConfig()
        {
            var dataRoot = Path.Combine(_root, "Data");
            var installation = Path.Combine(_root, "installation.json");
            var serverConfig = Path.Combine(_root, "Server", "appsettings.Production.json");

            SetupOperations.Configure(dataRoot, "inproc", "localhost", 5000, 8080, false, false, installation, serverConfig, null, "S-1");

            Assert.True(File.Exists(installation));
            Assert.False(File.Exists(serverConfig));
        }

        [Fact]
        public void Configure_InvalidInput_Throws()
        {
            Assert.Throws<InvalidOperationException>(() =>
                SetupOperations.Configure(_root, "ftp", "localhost", 5000, 8080, false, false, Path.Combine(_root, "i.json"), null, null, "S-1"));
            Assert.Throws<InvalidOperationException>(() =>
                SetupOperations.Configure("", "inproc", "localhost", 5000, 8080, false, false, Path.Combine(_root, "i.json"), null, null, "S-1"));
            Assert.Throws<InvalidOperationException>(() =>
                SetupOperations.Configure(_root, "inproc", "localhost", 70000, 8080, false, false, Path.Combine(_root, "i.json"), null, null, "S-1"));
            Assert.Throws<InvalidOperationException>(() =>
                SetupOperations.Configure(_root, "inproc", "localhost", 5000, 0, false, false, Path.Combine(_root, "i.json"), null, null, "S-1"));
        }

        [Fact]
        public void Configure_PreserveExisting_KeepsTransportPortsDatabaseAndJwt()
        {
            var dataRoot = Path.Combine(_root, "Data");
            var installation = Path.Combine(_root, "installation.json");
            var serverConfig = Path.Combine(_root, "Server", "appsettings.Production.json");

            SetupOperations.Configure(dataRoot, "http", "hb-host", 6123, 8081, true, false, installation, serverConfig, null, "S-1");
            var firstJwt = ReadJson(serverConfig)["Jwt"]!["Key"]!.GetValue<string>();

            var edited = ReadJson(installation);
            edited["database"]!["systemDatabase"] = "HB_Custom_System";
            File.WriteAllText(installation, edited.ToJsonString());

            SetupOperations.Configure(dataRoot, "inproc", "localhost", 5000, 8080, true, false, installation, serverConfig, null, null, preserveExisting: true);

            var install = ReadJson(installation);
            Assert.Equal("http", install["transport"]!.GetValue<string>());
            Assert.Equal("hb-host", install["server"]!["host"]!.GetValue<string>());
            Assert.Equal(6123, install["server"]!["port"]!.GetValue<int>());
            Assert.Equal(8081, install["web"]!["port"]!.GetValue<int>());
            Assert.Equal("HB_Custom_System", install["database"]!["systemDatabase"]!.GetValue<string>());
            Assert.Equal(firstJwt, ReadJson(serverConfig)["Jwt"]!["Key"]!.GetValue<string>());
        }

        [Fact]
        public void Configure_WithoutUserSid_DoesNotCreateSystemUserDirectory()
        {
            var dataRoot = Path.Combine(_root, "Data");
            var installation = Path.Combine(_root, "installation.json");

            SetupOperations.Configure(dataRoot, "inproc", "localhost", 5000, 8080, false, false, installation, null, null, null);

            Assert.False(Directory.Exists(Path.Combine(dataRoot, "Users")));
        }

        [Fact]
        public void CleanupFiles_RemovesGeneratedFilesAndEmptyWebDirectory()
        {
            var serverConfig = Path.Combine(_root, "Server", "appsettings.Production.json");
            var webDir = Path.Combine(_root, "Web");
            Directory.CreateDirectory(Path.GetDirectoryName(serverConfig)!);
            File.WriteAllText(serverConfig, "{}");
            Directory.CreateDirectory(webDir);
            File.WriteAllText(Path.Combine(webDir, "docker-compose.yml"), "services: {}");
            File.WriteAllText(Path.Combine(webDir, "start-web.cmd"), "@echo off");
            File.WriteAllText(Path.Combine(webDir, "stop-web.cmd"), "@echo off");

            var code = SetupOperations.CleanupFiles(serverConfig, webDir);

            Assert.Equal(0, code);
            Assert.False(File.Exists(serverConfig));
            Assert.False(Directory.Exists(webDir));
        }

        [Fact]
        public void CleanupFiles_KeepsWebDirectoryWithOtherFiles()
        {
            var webDir = Path.Combine(_root, "WebKeep");
            Directory.CreateDirectory(webDir);
            File.WriteAllText(Path.Combine(webDir, "docker-compose.yml"), "services: {}");
            var keep = Path.Combine(webDir, "custom.txt");
            File.WriteAllText(keep, "keep");

            SetupOperations.CleanupFiles(null, webDir);

            Assert.False(File.Exists(Path.Combine(webDir, "docker-compose.yml")));
            Assert.True(File.Exists(keep));
            Assert.True(Directory.Exists(webDir));
        }

        [Fact]
        public void Cleanup_RefusesSharedUserLocalDbInstance()
        {
            var dataDir = Path.Combine(_root, "Data");
            Directory.CreateDirectory(dataDir);
            var marker = Path.Combine(dataDir, "keep.mdf");
            File.WriteAllText(marker, "x");

            Assert.Throws<InvalidOperationException>(() =>
                SetupOperations.Cleanup(new CleanupOptions { Instance = "MSSQLLocalDB", DataDir = dataDir }));
            Assert.True(File.Exists(marker));
        }

        [Theory]
        [InlineData("(localdb)\\HomeBuhServer", "HomeBuhServer")]
        [InlineData("HomeBuhServer", "HomeBuhServer")]
        public void LocalDb_NormalizeInstance(string input, string expected)
        {
            Assert.Equal(expected, LocalDb.NormalizeInstance(input));
        }

        [Fact]
        public void FirewallArguments_CoverServerAndWebRules()
        {
            var add = SetupOperations.BuildFirewallAddArguments(SetupOperations.WebFirewallRuleName, 8080);
            Assert.Equal(new[]
            {
                "advfirewall", "firewall", "add", "rule",
                "name=HB 3.0 Web UI",
                "dir=in", "action=allow", "protocol=TCP", "localport=8080", "profile=any"
            }, add);

            var remove = SetupOperations.BuildFirewallRemoveArguments(SetupOperations.WebFirewallRuleName);
            Assert.Equal(new[]
            {
                "advfirewall", "firewall", "delete", "rule",
                "name=HB 3.0 Web UI"
            }, remove);
        }

        [Fact]
        public void FirewallAdd_RequiresPort()
        {
            Assert.Equal(1, SetupOperations.FirewallAdd("hb-host", null, null));
        }

        [Theory]
        [InlineData("localhost")]
        [InlineData("192.168.1.50")]
        public void FirewallAdd_PlansServerRuleForAnyHost(string host)
        {
            var rules = SetupOperations.GetFirewallRules(host, 5000, null);

            var rule = Assert.Single(rules);
            Assert.Equal(SetupOperations.FirewallRuleName, rule.Name);
            Assert.Equal(5000, rule.Port);
        }

        [Fact]
        public void FirewallAdd_PlansWebRule()
        {
            var rules = SetupOperations.GetFirewallRules("localhost", null, 8080);

            var rule = Assert.Single(rules);
            Assert.Equal(SetupOperations.WebFirewallRuleName, rule.Name);
            Assert.Equal(8080, rule.Port);
        }

        [Fact]
        public void InitOptions_ReadsServiceConfig()
        {
            var path = Path.Combine(_root, "init.json");
            File.WriteAllText(path, """
            {
              "instance": "HomeBuhServer",
              "dataDir": "C:\\ProgramData\\SARAFF\\HB 3.0\\Data\\Service",
              "systemDb": "HB_Primary_System",
              "tenantDb": "HB_Primary_Work",
              "tablespace": "primary",
              "adminUser": "admin",
              "adminPassword": "secret"
            }
            """);

            var options = SetupOperations.ReadInitOptions(path);

            Assert.Equal("HomeBuhServer", options.Instance);
            Assert.Equal("secret", options.AdminPassword);
            Assert.Equal("HB_Primary_System", options.SystemDb);
        }
    }
}
