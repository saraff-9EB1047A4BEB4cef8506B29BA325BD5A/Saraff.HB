using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;

namespace HB.Setup
{
    public static class SetupServiceHost
    {
        public static async Task<int> RunAsync(
            string serviceName,
            string configPath,
            string statusPath,
            Func<string, (bool Success, string Message)> operation)
        {
            var builder = Host.CreateDefaultBuilder();
            builder.UseWindowsService(options => options.ServiceName = serviceName);
            builder.ConfigureServices(services =>
            {
                services.AddSingleton(new ServiceRunState(statusPath, operation));
                services.AddHostedService<SetupHostedService>();
            });

            using var host = builder.Build();
            await host.RunAsync().ConfigureAwait(false);
            return Environment.ExitCode;
        }

        private sealed class ServiceRunState
        {
            public ServiceRunState(string statusPath, Func<string, (bool Success, string Message)> operation)
            {
                StatusPath = statusPath;
                Operation = operation;
            }

            public string StatusPath { get; }

            public Func<string, (bool Success, string Message)> Operation { get; }
        }

        private sealed class SetupHostedService : BackgroundService
        {
            private readonly ServiceRunState _state;
            private readonly IHostApplicationLifetime _lifetime;

            public SetupHostedService(ServiceRunState state, IHostApplicationLifetime lifetime)
            {
                _state = state;
                _lifetime = lifetime;
            }

            protected override Task ExecuteAsync(CancellationToken stoppingToken)
            {
                try
                {
                    var result = _state.Operation(_state.StatusPath);
                    if (!string.IsNullOrWhiteSpace(_state.StatusPath))
                    {
                        SetupOperations.WriteStatus(_state.StatusPath, result.Success, result.Message);
                    }

                    Environment.ExitCode = result.Success ? 0 : 1;
                }
                catch (Exception ex)
                {
                    if (!string.IsNullOrWhiteSpace(_state.StatusPath))
                    {
                        try
                        {
                            SetupOperations.WriteStatus(_state.StatusPath, false, ex.Message);
                        }
                        catch
                        {
                        }
                    }

                    Environment.ExitCode = 1;
                }
                finally
                {
                    _lifetime.StopApplication();
                }

                return Task.CompletedTask;
            }
        }
    }
}
