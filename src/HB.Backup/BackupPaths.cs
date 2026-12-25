using System.Globalization;
using System.Text;

namespace HB.Backup
{
    public static class BackupPaths
    {
        public static string DefaultDataRoot => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "SARAFF", "HB 3.0");

        public static string DefaultInstallationJson => Path.Combine(DefaultDataRoot, "installation.json");

        public static string DefaultServerConfig => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "SARAFF", "HB 3.0", "Server", "appsettings.Production.json");

        public static string DefaultTempRoot => Path.Combine(DefaultDataRoot, "Temp");

        public static string ScopeService => "service";

        public static string ScopeUser(string? userSid) => "user-" + SanitizeScopePart(string.IsNullOrWhiteSpace(userSid) ? "unknown" : userSid!);

        public static string SanitizeScopePart(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "unknown";
            }

            var builder = new StringBuilder(value.Length);
            foreach (var c in value.Trim())
            {
                builder.Append(char.IsLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '_');
            }

            return builder.ToString();
        }

        public static string ArchivePrefix(string scope) => "HB-backup-" + SanitizeScopePart(scope) + "-";

        public const string UsersSubdirectoryName = "users";

        public static string UserBackupDirectory(string backupRoot, string? userSid)
        {
            if (string.IsNullOrWhiteSpace(backupRoot))
            {
                return string.Empty;
            }

            var root = Path.GetFullPath(Environment.ExpandEnvironmentVariables(backupRoot.Trim()));
            var sid = SanitizeScopePart(string.IsNullOrWhiteSpace(userSid) ? "unknown" : userSid!);
            return Path.Combine(root, UsersSubdirectoryName, sid);
        }

        public static string ArchiveFileName(string scope, DateTimeOffset createdAtLocal)
            => ArchivePrefix(scope) + createdAtLocal.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".zip";

        public static string ResolveDataRoot(string? dataRoot, string? installationJsonPath)
        {
            if (!string.IsNullOrWhiteSpace(dataRoot))
            {
                return Path.GetFullPath(Environment.ExpandEnvironmentVariables(dataRoot!.Trim()));
            }

            if (!string.IsNullOrWhiteSpace(installationJsonPath))
            {
                var full = Path.GetFullPath(installationJsonPath!);
                var directory = Path.GetDirectoryName(full);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    return directory;
                }
            }

            return DefaultDataRoot;
        }

        public static void ValidateBackupDirectory(string? backupDirectory, string? dataRoot)
        {
            if (string.IsNullOrWhiteSpace(backupDirectory))
            {
                throw new InvalidOperationException("Каталог резервных копий не задан.");
            }

            string full;
            try
            {
                full = Path.GetFullPath(Environment.ExpandEnvironmentVariables(backupDirectory!.Trim()));
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Некорректный путь каталога резервных копий: " + backupDirectory, ex);
            }

            if (!string.IsNullOrWhiteSpace(dataRoot))
            {
                var root = Path.GetFullPath(Environment.ExpandEnvironmentVariables(dataRoot!.Trim()))
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var candidate = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (string.Equals(candidate, root, StringComparison.OrdinalIgnoreCase)
                    || candidate.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("Каталог резервных копий не может находиться внутри каталога данных: " + dataRoot);
                }
            }
        }

        public static string PrepareBackupDirectory(string? backupDirectory, string? dataRoot)
        {
            ValidateBackupDirectory(backupDirectory, dataRoot);
            var full = Path.TrimEndingDirectorySeparator(
                Path.GetFullPath(Environment.ExpandEnvironmentVariables(backupDirectory!.Trim())));
            Directory.CreateDirectory(full);
            return full;
        }
    }
}
