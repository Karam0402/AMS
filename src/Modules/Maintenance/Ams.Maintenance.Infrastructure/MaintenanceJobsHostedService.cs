using Ams.Maintenance.Application;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ams.Maintenance.Infrastructure;

/// <summary>Runs <see cref="MaintenanceJobs"/> at start-up and then every few minutes.</summary>
internal sealed partial class MaintenanceJobsHostedService(IServiceScopeFactory scopes, IOptions<MaintenanceJobOptions> options, ILogger<MaintenanceJobsHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, options.Value.IntervalMinutes)));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<MaintenanceJobs>().RunAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogRunFailed(ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Maintenance jobs failed; they will run again at the next interval")]
    private partial void LogRunFailed(Exception exception);
}
