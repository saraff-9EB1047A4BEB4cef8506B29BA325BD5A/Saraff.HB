using HB.Backup;

namespace HB.Server
{
    public sealed class ManualBackupRunner
    {
        private readonly object _sync = new();
        private bool _running;
        private string? _lastArchive;
        private string? _lastError;
        private DateTimeOffset? _lastFinishedUtc;

        public bool TryStart(BackupRequest request, ILogger logger)
        {
            lock (_sync)
            {
                if (_running)
                {
                    return false;
                }

                _running = true;
            }

            _ = Task.Run(() =>
            {
                string? archive = null;
                string? error = null;
                try
                {
                    var result = BackupService.Create(request);
                    archive = result.ArchivePath;
                    logger.LogInformation(
                        "Manual backup completed: archive={Archive}, databases={Databases}, size={Size}",
                        result.ArchivePath,
                        string.Join(",", result.Databases),
                        result.SizeBytes);
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    logger.LogError(ex, "Manual backup failed: {Message}", ex.Message);
                }
                finally
                {
                    lock (_sync)
                    {
                        _running = false;
                        if (archive is not null)
                        {
                            _lastArchive = archive;
                        }

                        _lastError = error;
                        _lastFinishedUtc = DateTimeOffset.UtcNow;
                    }
                }
            });

            return true;
        }

        public object GetStatus()
        {
            lock (_sync)
            {
                return new
                {
                    running = _running,
                    lastArchive = _lastArchive is null ? null : Path.GetFileName(_lastArchive),
                    lastError = _lastError,
                    lastFinishedUtc = _lastFinishedUtc
                };
            }
        }
    }
}
