using System.Diagnostics;
using Microsoft.Data.SqlClient;

namespace HB.Server
{
    public static class LocalDbWarmup
    {
        public static string? GetLocalDbInstanceName(string? connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                return null;
            }

            try
            {
                var builder = new SqlConnectionStringBuilder(connectionString);
                var source = builder.DataSource?.Trim();
                const string prefix = @"(localdb)\";
                if (string.IsNullOrWhiteSpace(source) || !source!.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                var instance = source[prefix.Length..].Trim();
                return instance.Length == 0 ? null : instance;
            }
            catch
            {
                return null;
            }
        }

        public static void EnsureStarted(string? connectionString, int timeoutSeconds = 30)
        {
            var instance = GetLocalDbInstanceName(connectionString);
            if (instance is null)
            {
                return;
            }

            var timeout = TimeSpan.FromSeconds(Math.Max(1, timeoutSeconds));
            var stopwatch = Stopwatch.StartNew();
            Exception? lastError = null;
            while (stopwatch.Elapsed < timeout)
            {
                if (TryStart(instance, out lastError))
                {
                    return;
                }

                Thread.Sleep(500);
            }

            throw new InvalidOperationException(
                $"Не удалось запустить экземпляр LocalDB «{instance}» за {timeoutSeconds} с. {lastError?.Message}".Trim(),
                lastError);
        }

        private static bool TryStart(string instance, out Exception? error)
        {
            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = "sqllocaldb",
                    Arguments = "start \"" + instance.Replace("\"", string.Empty) + "\"",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using var process = Process.Start(startInfo);
                if (process is null)
                {
                    error = new InvalidOperationException("Процесс sqllocaldb не запущен.");
                    return false;
                }

                var output = process.StandardOutput.ReadToEnd();
                var errorText = process.StandardError.ReadToEnd();
                if (!process.WaitForExit(10000))
                {
                    try
                    {
                        process.Kill(entireProcessTree: true);
                    }
                    catch
                    {
                    }

                    error = new TimeoutException("sqllocaldb start не завершился за 10 с.");
                    return false;
                }

                if (process.ExitCode == 0)
                {
                    error = null;
                    return true;
                }

                error = new InvalidOperationException($"sqllocaldb start завершился с кодом {process.ExitCode}: {output} {errorText}".Trim());
                return false;
            }
            catch (Exception ex)
            {
                error = ex;
                return false;
            }
        }
    }
}
