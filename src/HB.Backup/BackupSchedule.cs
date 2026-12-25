using System.Globalization;

namespace HB.Backup
{
    public static class BackupSchedule
    {
        public const string DefaultDailyTime = "02:00";

        public static bool TryParseDailyTime(string? value, out TimeSpan time)
        {
            time = TimeSpan.Zero;
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            var parts = value.Trim().Split(':');
            if (parts.Length != 2)
            {
                return false;
            }

            if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var hours)
                || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minutes))
            {
                return false;
            }

            if (hours is < 0 or > 23 || minutes is < 0 or > 59)
            {
                return false;
            }

            time = new TimeSpan(hours, minutes, 0);
            return true;
        }

        public static TimeSpan ParseDailyTime(string? value)
        {
            if (!TryParseDailyTime(value, out var time))
            {
                throw new InvalidOperationException("Время резервного копирования должно быть в формате ЧЧ:ММ (00:00..23:59).");
            }

            return time;
        }

        public static string NormalizeDailyTime(string? value)
            => TryParseDailyTime(value, out var time)
                ? time.ToString(@"hh\:mm", CultureInfo.InvariantCulture)
                : DefaultDailyTime;

        public static DateTimeOffset NextRun(DateTimeOffset now, TimeSpan dailyTime)
        {
            var candidate = new DateTimeOffset(now.Year, now.Month, now.Day, 0, 0, 0, now.Offset).Add(dailyTime);
            return candidate <= now ? candidate.AddDays(1) : candidate;
        }

        public static bool ShouldCatchUp(DateTimeOffset now, DateTimeOffset? lastBackupLocal)
        {
            if (lastBackupLocal is null)
            {
                return true;
            }

            return now - lastBackupLocal.Value >= TimeSpan.FromHours(24);
        }
    }
}
