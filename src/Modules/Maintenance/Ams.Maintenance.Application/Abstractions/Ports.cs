using Ams.SharedKernel.Api;

namespace Ams.Maintenance.Application.Abstractions;

public interface IPlanRepository
{
    Task<PagedList<PlanListItem>> ListAsync(string? search, string? assetTag, bool includeInactive, int page, int pageSize, CancellationToken cancellationToken);

    Task<PlanDetails?> GetAsync(string code, CancellationToken cancellationToken);

    Task<bool> SaveAsync(string code, PlanFields fields, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    /// <summary>Creates work orders for due plans (or for one plan now when <paramref name="planCode"/> is given).</summary>
    Task<IReadOnlyList<string>> GenerateDueAsync(string? planCode, int? actAsTenantId, CancellationToken cancellationToken);
}

public interface IWorkOrderRepository
{
    Task<PagedList<WorkOrderListItem>> SearchAsync(WorkOrderSearch search, int page, int pageSize, CancellationToken cancellationToken);

    Task<WorkOrderDetails?> GetAsync(string workOrderNo, CancellationToken cancellationToken);

    Task<string> CreateAsync(NewWorkOrder workOrder, CancellationToken cancellationToken);

    Task ActAsync(string workOrderNo, WorkOrderStep step, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    Task<MaintenanceDashboard> DashboardAsync(CancellationToken cancellationToken);

    Task<AssetMaintenanceSummary> AssetSummaryAsync(string assetTag, CancellationToken cancellationToken);
}

public interface ITicketRepository
{
    Task<IReadOnlyList<TicketCategoryItem>> ListCategoriesAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<bool> SaveCategoryAsync(string code, TicketCategoryFields fields, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    Task<TicketSettings> GetSettingsAsync(CancellationToken cancellationToken);

    Task SaveSettingsAsync(string? slaJson, string? transitionsJson, string? calendarJson, CancellationToken cancellationToken);

    Task<PagedList<TicketListItem>> SearchAsync(TicketSearch search, bool onlyMine, int page, int pageSize, CancellationToken cancellationToken);

    Task<(TicketDetails? Ticket, IReadOnlyList<string> NextStatuses)> GetAsync(string ticketNo, bool onlyMine, CancellationToken cancellationToken);

    Task<string> CreateAsync(NewTicket ticket, CancellationToken cancellationToken);

    Task UpdateAsync(string ticketNo, TicketFields fields, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    Task AssignAsync(string ticketNo, string? assignedUserName, string? remarks, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    Task ChangeStatusAsync(string ticketNo, string toStatus, bool canWork, bool onlyMine, string? remarks, string? resolution, string? rootCause, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    Task EscalateAsync(string ticketNo, string? remarks, CancellationToken cancellationToken);

    Task CommentAsync(string ticketNo, string body, bool isInternal, bool canWork, bool onlyMine, CancellationToken cancellationToken);

    Task<TicketActivity> ActivityAsync(string ticketNo, bool onlyMine, bool includeInternal, CancellationToken cancellationToken);

    Task<TicketDashboard> DashboardAsync(CancellationToken cancellationToken);

    Task<int> EscalateDueAsync(int tenantId, CancellationToken cancellationToken);
}

public interface IMaintenanceJobRepository
{
    Task<IReadOnlyList<JobTenant>> ListTenantsAsync(CancellationToken cancellationToken);
}
