using System.Globalization;

namespace HB.Backup
{
    public static class BackupRetention
    {
        public static IReadOnlyList<string> Apply(string backupDirectory, string prefix, int keep)
        {
            var warnings = new List<string>();
            if (keep < 1 || !Directory.Exists(backupDirectory))
            {
                return warnings;
            }

            var archives = new List<(string Path, DateTime Stamp)>();
            foreach (var path in Directory.EnumerateFiles(backupDirectory, prefix + "*.zip", SearchOption.TopDirectoryOnly))
            {
                if (TryParseArchiveName(Path.GetFileName(path), prefix, out var stamp))
                {
                    archives.Add((path, stamp));
                }
            }

            foreach (var item in archives.OrderByDescending(a => a.Stamp).Skip(keep))
            {
                try
                {
                    File.Delete(item.Path);
                }
                catch (Exception ex)
                {
                    warnings.Add($"Не удалось удалить старый архив {Path.GetFileName(item.Path)}: {ex.Message}");
                }
            }

            return warnings;
        }

        public static DateTimeOffset? FindLatestLocal(string backupDirectory, string scope)
        {
            if (string.IsNullOrWhiteSpace(backupDirectory) || !Directory.Exists(backupDirectory))
            {
                return null;
            }

            var prefix = BackupPaths.ArchivePrefix(scope);
            DateTimeOffset? latest = null;
            foreach (var path in Directory.EnumerateFiles(backupDirectory, prefix + "*.zip", SearchOption.TopDirectoryOnly))
            {
                if (TryParseArchiveName(Path.GetFileName(path), prefix, out var stamp))
                {
                    var stampOffset = new DateTimeOffset(stamp, TimeZoneInfo.Local.GetUtcOffset(stamp));
                    if (latest is null || stampOffset > latest.Value)
                    {
                        latest = stampOffset;
                    }
                }
            }

            return latest;
        }

        private static bool TryParseArchiveName(string fileName, string prefix, out DateTime stamp)
        {
            stamp = default;
            if (!fileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                || !fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var middle = fileName[prefix.Length..^4];
            return DateTime.TryParseExact(middle, "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out stamp);
        }
    }
}
