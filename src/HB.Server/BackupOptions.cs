using HB.Backup;

namespace HB.Server
{
    public sealed class BackupOptions
    {
        public bool Enabled { get; init; } = true;

        public string? Directory { get; init; }

        public TimeSpan DailyTime { get; init; } = TimeSpan.FromHours(2);

        public int Keep { get; init; } = 14;

        public bool IncludeSecrets { get; init; }

        public bool IncludeLogs { get; init; }

        public bool IsConfigured => Enabled && !string.IsNullOrWhiteSpace(Directory);

        public string ResolveDirectory()
            => string.IsNullOrWhiteSpace(Directory)
                ? string.Empty
                : Path.GetFullPath(Environment.ExpandEnvironmentVariables(Directory.Trim()));

        public static BackupOptions FromConfiguration(IConfiguration configuration)
        {
            var section = configuration.GetSection("Backup");
            var enabled = !bool.TryParse(section["Enabled"], out var parsedEnabled) || parsedEnabled;
            var keep = int.TryParse(section["Keep"], out var parsedKeep) && parsedKeep is >= 1 and <= 3650 ? parsedKeep : 14;
            var dailyTime = BackupSchedule.TryParseDailyTime(section["DailyTime"], out var parsedTime) ? parsedTime : TimeSpan.FromHours(2);
            var includeSecrets = bool.TryParse(section["IncludeSecrets"], out var secrets) && secrets;
            var includeLogs = bool.TryParse(section["IncludeLogs"], out var logs) && logs;
            return new BackupOptions
            {
                Enabled = enabled,
                Directory = string.IsNullOrWhiteSpace(section["Directory"]) ? null : section["Directory"]!.Trim(),
                DailyTime = dailyTime,
                Keep = keep,
                IncludeSecrets = includeSecrets,
                IncludeLogs = includeLogs
            };
        }
    }
}
