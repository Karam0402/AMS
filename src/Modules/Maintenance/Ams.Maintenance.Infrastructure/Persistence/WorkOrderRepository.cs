using Ams.Infrastructure.Data.Sql;
using Ams.Maintenance.Application.Abstractions;
using Ams.SharedKernel.Api;

namespace Ams.Maintenance.Infrastructure.Persistence;

internal sealed class WorkOrderRepository(IStoredProcedureExecutor sp) : IWorkOrderRepository
{
    public Task<PagedList<WorkOrderListItem>> SearchAsync(WorkOrderSearch s, int page, int pageSize, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Maintenance.usp_WorkOrder_Search", new
            {
                s.Search,
                s.Status,
                s.WorkType,
                s.AssetTag,
                s.AssignedToMe,
                s.Overdue,
                s.DueWithinDays,
                PageNumber = page,
                PageSize = pageSize,
            }),
            async grid =>
            {
                var items = (await grid.ReadAsync<WorkOrderListItem>().ConfigureAwait(false)).ToList();
                return new PagedList<WorkOrderListItem>(items, page, pageSize, await grid.ReadSingleAsync<long>().ConfigureAwait(false));
            },
            cancellationToken);

    public Task<WorkOrderDetails?> GetAsync(string workOrderNo, CancellationToken cancellationToken) =>
        sp.QuerySingleOrDefaultAsync<WorkOrderDetails>(new SpCommand("Maintenance.usp_WorkOrder_Get", new { WorkOrderNo = workOrderNo }), cancellationToken);

    public async Task<string> CreateAsync(NewWorkOrder w, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<string>(
            new SpCommand("Maintenance.usp_WorkOrder_Create", new
            {
                w.AssetTag,
                w.TicketNo,
                w.Title,
                w.Description,
                w.Priority,
                DueDate = w.DueDate?.ToDateTime(TimeOnly.MinValue),
                w.AssignedUserName,
            }),
            cancellationToken).ConfigureAwait(false)
        ?? throw new InvalidOperationException("Maintenance.usp_WorkOrder_Create returned no number.");

    public Task ActAsync(string workOrderNo, WorkOrderStep s, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        sp.QuerySingleOrDefaultAsync<string>(
            new SpCommand("Maintenance.usp_WorkOrder_Act", new
            {
                WorkOrderNo = workOrderNo,
                s.Action,
                s.CanManage,
                s.AssignedUserName,
                DueDate = s.DueDate?.ToDateTime(TimeOnly.MinValue),
                s.ChecklistJson,
                s.LaborCost,
                s.PartsCost,
                s.OtherCost,
                s.DowntimeMinutes,
                s.CompletionNotes,
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken);

    public Task<MaintenanceDashboard> DashboardAsync(CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Maintenance.usp_Dashboard"),
            async grid => new MaintenanceDashboard
            {
                Totals = await grid.ReadSingleAsync<MaintenanceTotals>().ConfigureAwait(false),
                Months = (await grid.ReadAsync<MaintenanceMonth>().ConfigureAwait(false)).ToList(),
                TopAssets = (await grid.ReadAsync<CostlyAsset>().ConfigureAwait(false)).ToList(),
            },
            cancellationToken);

    public async Task<AssetMaintenanceSummary> AssetSummaryAsync(string assetTag, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<AssetMaintenanceSummary>(new SpCommand("Maintenance.usp_AssetSummary", new { AssetTag = assetTag }), cancellationToken).ConfigureAwait(false)
        ?? new AssetMaintenanceSummary();
}
