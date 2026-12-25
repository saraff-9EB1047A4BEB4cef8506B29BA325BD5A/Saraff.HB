using System.Security.Principal;
using System.Text.Json;
using HB.Backup;

namespace HB.Client.Tree
{
    public sealed class InstallationSettings
    {
        public string Transport { get; set; } = "inproc";

        public ServerSettings Server { get; set; } = new();

        public DatabaseSettings Database { get; set; } = new();

        public BackupSettings Backup { get; set; } = new();
    }

    public sealed class ServerSettings
    {
        public string Host { get; set; } = "localhost";

        public int Port { get; set; } = 5000;

        public string? Url { get; set; }

        public string ResolveUrl()
        {
            if (!string.IsNullOrWhiteSpace(Url))
            {
                return Url!.Trim().TrimEnd('/');
            }

            var host = string.IsNullOrWhiteSpace(Host) ? "localhost" : Host.Trim();
            var port = Port is >= 1 and <= 65535 ? Port : 5000;
            return $"http://{host}:{port}";
        }
    }

    public sealed class DatabaseSettings
    {
        public string Instance { get; set; } = @"(localdb)\MSSQLLocalDB";

        public string Master { get; set; } = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true";

        public string SystemDatabase { get; set; } = "HB_Primary_System";

        public string TenantDatabase { get; set; } = "HB_Primary_Work";

        public string Tablespace { get; set; } = "primary";

        public string? DataDirectory { get; set; }
    }

    public sealed class ClientOverrides
    {
        public string? Transport { get; set; }

        public string? ServerUrl { get; set; }

        public string? Master { get; set; }

        public string? SystemDatabase { get; set; }

        public string? TenantDatabase { get; set; }

        public string? Tablespace { get; set; }

        public string? DataDirectory { get; set; }
    }

    public sealed class EffectiveClientSettings
    {
        public string Transport { get; set; } = "inproc";

        public string ServerUrl { get; set; } = "http://localhost:5000";

        public string Master { get; set; } = string.Empty;

        public string SystemDatabase { get; set; } = string.Empty;

        public string TenantDatabase { get; set; } = string.Empty;

        public string Tablespace { get; set; } = string.Empty;

        public string DataDirectory { get; set; } = string.Empty;
    }

    public sealed class InstallationSettingsService
    {
        public const string EnvironmentVariable = "HB_INSTALLATION_CONFIG";

        public static string DefaultFilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "SARAFF", "HB 3.0", "installation.json");

        public static string DefaultDataDirectory => Path.Combine(Path.GetTempPath(), "kilo", "hb-tree");

        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        public static InstallationSettings Defaults() => new();

        public InstallationSettingsService()
            : this(DefaultFilePath)
        {
        }

        public InstallationSettingsService(string filePath)
        {
            FilePath = filePath;
        }

        public string FilePath { get; }

        public InstallationSettings Load()
        {
            try
            {
                if (!File.Exists(FilePath))
                {
                    return Defaults();
                }

                var settings = JsonSerializer.Deserialize<InstallationSettings>(File.ReadAllText(FilePath), Json) ?? Defaults();
                return Normalize(settings);
            }
            catch
            {
                return Defaults();
            }
        }

        public static string? ResolveDataDirectory(string? configuredRoot, string? userSid = null)
        {
            if (string.IsNullOrWhiteSpace(configuredRoot))
            {
                return null;
            }

            var root = ExpandPath(configuredRoot);
            var sid = string.IsNullOrWhiteSpace(userSid) ? CurrentUserSid() : userSid!;
            return Path.Combine(root, sid);
        }

        public static EffectiveClientSettings Resolve(InstallationSettings settings, ClientOverrides overrides, string? userSid = null)
        {
            settings = Normalize(settings);
            var transport = NormalizeTransport(overrides.Transport) ?? NormalizeTransport(settings.Transport) ?? "inproc";
            var serverUrl = !string.IsNullOrWhiteSpace(overrides.ServerUrl)
                ? overrides.ServerUrl!.Trim().TrimEnd('/')
                : settings.Server.ResolveUrl();
            var configuredDataDirectory = !string.IsNullOrWhiteSpace(overrides.DataDirectory)
                ? ExpandPath(overrides.DataDirectory!)
                : ResolveDataDirectory(settings.Database.DataDirectory, userSid) ?? DefaultDataDirectory;

            return new EffectiveClientSettings
            {
                Transport = transport,
                ServerUrl = serverUrl,
                Master = string.IsNullOrWhiteSpace(overrides.Master) ? settings.Database.Master : overrides.Master!,
                SystemDatabase = string.IsNullOrWhiteSpace(overrides.SystemDatabase) ? settings.Database.SystemDatabase : overrides.SystemDatabase!,
                TenantDatabase = string.IsNullOrWhiteSpace(overrides.TenantDatabase) ? settings.Database.TenantDatabase : overrides.TenantDatabase!,
                Tablespace = string.IsNullOrWhiteSpace(overrides.Tablespace) ? settings.Database.Tablespace : overrides.Tablespace!,
                DataDirectory = configuredDataDirectory
            };
        }

        public static string ExpandPath(string path)
        {
            return Environment.ExpandEnvironmentVariables(path.Trim());
        }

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

        public static string? NormalizeTransport(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            return string.Equals(value.Trim(), "http", StringComparison.OrdinalIgnoreCase)
                ? "http"
                : string.Equals(value.Trim(), "inproc", StringComparison.OrdinalIgnoreCase)
                    ? "inproc"
                    : null;
        }

        private static InstallationSettings Normalize(InstallationSettings settings)
        {
            settings.Transport = NormalizeTransport(settings.Transport) ?? "inproc";
            settings.Server ??= new ServerSettings();
            settings.Database ??= new DatabaseSettings();
            settings.Server.Host = string.IsNullOrWhiteSpace(settings.Server.Host) ? "localhost" : settings.Server.Host.Trim();
            settings.Server.Port = settings.Server.Port is >= 1 and <= 65535 ? settings.Server.Port : 5000;
            settings.Server.Url = string.IsNullOrWhiteSpace(settings.Server.Url) ? null : settings.Server.Url!.Trim();
            settings.Database.Instance = string.IsNullOrWhiteSpace(settings.Database.Instance) ? @"(localdb)\MSSQLLocalDB" : settings.Database.Instance.Trim();
            settings.Database.Master = string.IsNullOrWhiteSpace(settings.Database.Master)
                ? @"Server=(localdb)\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true"
                : settings.Database.Master.Trim();
            settings.Database.SystemDatabase = string.IsNullOrWhiteSpace(settings.Database.SystemDatabase) ? "HB_Primary_System" : settings.Database.SystemDatabase.Trim();
            settings.Database.TenantDatabase = string.IsNullOrWhiteSpace(settings.Database.TenantDatabase) ? "HB_Primary_Work" : settings.Database.TenantDatabase.Trim();
            settings.Database.Tablespace = string.IsNullOrWhiteSpace(settings.Database.Tablespace) ? "primary" : settings.Database.Tablespace.Trim();
            settings.Database.DataDirectory = string.IsNullOrWhiteSpace(settings.Database.DataDirectory) ? null : settings.Database.DataDirectory!.Trim();
            settings.Backup ??= new BackupSettings();
            settings.Backup.Normalize();
            return settings;
        }
    }
}
