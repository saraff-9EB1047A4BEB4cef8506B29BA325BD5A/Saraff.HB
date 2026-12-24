using System.Text;
using Microsoft.Extensions.Logging;

namespace HB.Server
{
    public sealed class FileLoggerProvider : ILoggerProvider
    {
        private readonly string _directory;
        private readonly object _sync = new();

        public FileLoggerProvider(string directory)
        {
            _directory = directory;
        }

        public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

        public void Dispose()
        {
        }

        private void Write(string category, LogLevel level, string message, Exception? exception)
        {
            try
            {
                lock (_sync)
                {
                    Directory.CreateDirectory(_directory);
                    var path = Path.Combine(_directory, "server-" + DateTime.Now.ToString("yyyyMMdd") + ".log");
                    var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{level}] {category}: {message}";
                    if (exception is not null)
                    {
                        line += Environment.NewLine + exception;
                    }

                    File.AppendAllText(path, line + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch
            {
            }
        }

        private sealed class FileLogger : ILogger
        {
            private readonly FileLoggerProvider _provider;
            private readonly string _category;

            public FileLogger(FileLoggerProvider provider, string category)
            {
                _provider = provider;
                _category = category;
            }

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (!IsEnabled(logLevel))
                {
                    return;
                }

                _provider.Write(_category, logLevel, formatter(state, exception), exception);
            }
        }
    }
}
