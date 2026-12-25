using System.Globalization;

namespace HB.Backup
{
    public sealed class BackupSettings
    {
        public bool Enabled { get; set; } = true;

        public string? Directory { get; set; }

        public string DailyTime { get; set; } = BackupSchedule.DefaultDailyTime;

        public int Keep { get; set; } = 14;

        public bool IncludeSecrets { get; set; }

        public bool IncludeLogs { get; set; }

        public bool IsConfigured => Enabled && !string.IsNullOrWhiteSpace(Directory);

        public string ResolveDirectory()
        {
            if (string.IsNullOrWhiteSpace(Directory))
            {
                return string.Empty;
            }

            return Path.GetFullPath(Environment.ExpandEnvironmentVariables(Directory!.Trim()));
        }

        public void Normalize()
        {
            DailyTime = BackupSchedule.NormalizeDailyTime(DailyTime);
            Keep = Keep is >= 1 and <= 3650 ? Keep : 14;
        }
    }
}
