using Ams.Maintenance.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace Ams.Maintenance.Application;

public sealed class MaintenanceJobOptions
{
    public const string SectionName = "MaintenanceJobs";

    public bool Enabled { get; set; } = true;

    /// <summary>How often due plans become work orders and late tickets are escalated.</summary>
    public int IntervalMinutes { get; set; } = 15;
}

/// <summary>
/// The periodic work of the module, for every active tenant: create work orders for due maintenance plans, and escalate
/// tickets past their SLA targets. One tenant's failure is logged and does not stop the others.
/// </summary>
public sealed partial class MaintenanceJobs(IMaintenanceJobRepository jobs, IPlanRepository plans, ITicketRepository tickets, ILogger<MaintenanceJobs> logger)
{
    public async Task<(int WorkOrders, int Escalated)> RunAsync(CancellationToken cancellationToken)
    {
        var (created, escalated) = (0, 0);
        foreach (var tenant in await jobs.ListTenantsAsync(cancellationToken).ConfigureAwait(false))
        {
            try
            {
                created += (await plans.GenerateDueAsync(null, tenant.TenantId, cancellationToken).ConfigureAwait(false)).Count;
                escalated += await tickets.EscalateDueAsync(tenant.TenantId, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogTenantFailed(ex, tenant.Code);
            }
        }

        if (created + escalated > 0)
        {
            LogRun(created, escalated);
        }

        return (created, escalated);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Maintenance jobs failed for tenant {TenantCode}")]
    private partial void LogTenantFailed(Exception exception, string tenantCode);

    [LoggerMessage(Level = LogLevel.Information, Message = "Maintenance jobs created {WorkOrders} work orders and escalated {Escalated} tickets")]
    private partial void LogRun(int workOrders, int escalated);
}
