using System.Diagnostics;
using Microsoft.Data.SqlClient;

namespace HB.Backup
{
    public static class LocalDbInstance
    {
        public const string Prefix = @"(localdb)\";

        public static string NormalizeInstance(string value)
        {
            var trimmed = (value ?? string.Empty).Trim();
            if (trimmed.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed[Prefix.Length..].Trim();
            }

            if (trimmed.Length == 0)
            {
                throw new ArgumentException("Имя экземпляра LocalDB не задано.");
            }

            return trimmed;
        }

        public static string MasterConnectionString(string instance)
            => $"Server={Prefix}{NormalizeInstance(instance)};Integrated Security=true;TrustServerCertificate=true";

        public static string DatabaseConnectionString(string instance, string database)
            => $"Server={Prefix}{NormalizeInstance(instance)};Database={database};Integrated Security=true;TrustServerCertificate=true";

        public static string? TryGetInstanceName(string? connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                return null;
            }

            try
            {
                var builder = new SqlConnectionStringBuilder(connectionString);
                var source = builder.DataSource?.Trim();
                if (string.IsNullOrWhiteSpace(source) || !source!.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                var instance = source[Prefix.Length..].Trim();
                return instance.Length == 0 ? null : instance;
            }
            catch
            {
                return null;
            }
        }

        public static void EnsureStarted(string instance)
        {
            instance = NormalizeInstance(instance);
            if (!InstanceExists(instance))
            {
                var created = RunSqlLocalDb($"create \"{Escape(instance)}\" -s");
                if (!InstanceExists(instance))
                {
                    throw new InvalidOperationException($"Не удалось создать экземпляр LocalDB «{instance}»: {created.Output}".Trim());
                }
            }

            var started = RunSqlLocalDb($"start \"{Escape(instance)}\"");
            if (!started.Success && !started.Output.Contains("already", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Не удалось запустить экземпляр LocalDB «{instance}»: {started.Output}".Trim());
            }
        }

        public static bool InstanceExists(string instance)
        {
            var normalized = NormalizeInstance(instance);
            var result = RunSqlLocalDb("info");
            if (!result.Success)
            {
                return false;
            }

            return result.Output
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Any(line => string.Equals(line.Trim(), normalized, StringComparison.OrdinalIgnoreCase));
        }

        public static void StopAndDelete(string instance)
        {
            instance = NormalizeInstance(instance);
            RunSqlLocalDb($"stop \"{Escape(instance)}\" -k");
            RunSqlLocalDb($"delete \"{Escape(instance)}\"");
        }

        private static (bool Success, string Output) RunSqlLocalDb(string arguments)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "sqllocaldb",
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Не удалось запустить sqllocaldb.");
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(30000))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                }

                return (false, "sqllocaldb не завершился за 30 с.");
            }

            var output = stdoutTask.GetAwaiter().GetResult() + stderrTask.GetAwaiter().GetResult();
            return (process.ExitCode == 0, output);
        }

        private static string Escape(string value) => value.Replace("\"", string.Empty);
    }
}
