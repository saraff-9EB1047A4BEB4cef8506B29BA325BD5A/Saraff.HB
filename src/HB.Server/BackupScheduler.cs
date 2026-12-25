using HB.Backup;

namespace HB.Server
{
    public sealed class BackupScheduler : BackgroundService
    {
        private readonly BackupOptions _options;
        private readonly IConfiguration _configuration;
        private readonly ILogger<BackupScheduler> _logger;

        public BackupScheduler(BackupOptions options, IConfiguration configuration, ILogger<BackupScheduler> logger)
        {
            _options = options;
            _configuration = configuration;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation(
                "Backup scheduler started: directory={Directory}, dailyTime={DailyTime}, keep={Keep}",
                _options.ResolveDirectory(),
                _options.DailyTime,
                _options.Keep);

            try
            {
                var latest = BackupRetention.FindLatestLocal(_options.ResolveDirectory(), BackupPaths.ScopeService);
                if (BackupSchedule.ShouldCatchUp(DateTimeOffset.Now, latest))
                {
                    var runStarted = DateTimeOffset.Now;
                    await RunBackupAsync(stoppingToken).ConfigureAwait(false);
                    latest = runStarted;
                }

                while (!stoppingToken.IsCancellationRequested)
                {
                    var now = DateTimeOffset.Now;
                    var next = BackupSchedule.NextRun(now, _options.DailyTime);
                    if (latest is not null && next < latest.Value.AddHours(24) - TimeSpan.FromMinutes(5))
                    {
                        next = next.AddDays(1);
                    }

                    var delay = next - now;
                    if (delay > TimeSpan.Zero)
                    {
                        await Task.Delay(delay, stoppingToken).ConfigureAwait(false);
                    }

                    var runStarted = DateTimeOffset.Now;
                    await RunBackupAsync(stoppingToken).ConfigureAwait(false);
                    latest = runStarted;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
            }
        }

        private Task RunBackupAsync(CancellationToken cancellationToken)
        {
            return Task.Run(() =>
            {
                try
                {
                    var request = ServerBackup.CreateRequest(_configuration, _options);
                    var result = BackupService.Create(request);
                    _logger.LogInformation(
                        "Backup completed: archive={Archive}, databases={Databases}, size={Size}",
                        result.ArchivePath,
                        string.Join(",", result.Databases),
                        result.SizeBytes);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Backup failed: {Message}", ex.Message);
                }
            }, cancellationToken);
        }
    }
}
