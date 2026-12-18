using Ams.Infrastructure.Data.Sql;
using Ams.Maintenance.Application.Abstractions;
using Ams.SharedKernel.Api;

namespace Ams.Maintenance.Infrastructure.Persistence;

internal sealed class TicketRepository(IStoredProcedureExecutor sp) : ITicketRepository, IMaintenanceJobRepository
{
    public Task<IReadOnlyList<TicketCategoryItem>> ListCategoriesAsync(bool includeInactive, CancellationToken cancellationToken) =>
        sp.QueryAsync<TicketCategoryItem>(new SpCommand("Ticket.usp_Category_List", new { IncludeInactive = includeInactive }), cancellationToken);

    public async Task<bool> SaveCategoryAsync(string code, TicketCategoryFields f, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<bool>(
            new SpCommand("Ticket.usp_Category_Save", new
            {
                Code = code,
                f.Name,
                f.DefaultPriority,
                f.DefaultAssigneeUserName,
                f.EscalationUserName,
                f.Description,
                f.IsActive,
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken).ConfigureAwait(false);

    public Task<TicketSettings> GetSettingsAsync(CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Ticket.usp_Settings_Get"),
            async grid => new TicketSettings(
                (await grid.ReadAsync<SlaTarget>().ConfigureAwait(false)).ToList(),
                (await grid.ReadAsync<WorkflowStep>().ConfigureAwait(false)).ToList(),
                await grid.ReadSingleAsync<bool>().ConfigureAwait(false),
                new SlaClock(
                    await grid.ReadSingleAsync<string>().ConfigureAwait(false),
                    (await grid.ReadAsync<SlaWorkingDay>().ConfigureAwait(false)).ToList(),
                    (await grid.ReadAsync<SlaHoliday>().ConfigureAwait(false)).ToList())),
            cancellationToken);

    public Task SaveSettingsAsync(string? slaJson, string? transitionsJson, string? calendarJson, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(new SpCommand("Ticket.usp_Settings_Save", new { SlaJson = slaJson, TransitionsJson = transitionsJson, CalendarJson = calendarJson }), cancellationToken);

    public Task<PagedList<TicketListItem>> SearchAsync(TicketSearch s, bool onlyMine, int page, int pageSize, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Ticket.usp_Ticket_Search", new
            {
                OnlyMine = onlyMine,
                s.Search,
                s.Status,
                s.Priority,
                s.CategoryCode,
                s.AssignedUserName,
                s.AssignedToMe,
                s.Unassigned,
                s.AssetTag,
                s.Breached,
                s.Escalated,
                PageNumber = page,
                PageSize = pageSize,
            }),
            async grid =>
            {
                var items = (await grid.ReadAsync<TicketListItem>().ConfigureAwait(false)).ToList();
                return new PagedList<TicketListItem>(items, page, pageSize, await grid.ReadSingleAsync<long>().ConfigureAwait(false));
            },
            cancellationToken);

    public Task<(TicketDetails? Ticket, IReadOnlyList<string> NextStatuses)> GetAsync(string ticketNo, bool onlyMine, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Ticket.usp_Ticket_Get", new { TicketNo = ticketNo, OnlyMine = onlyMine }),
            async grid =>
            {
                var ticket = await grid.ReadSingleOrDefaultAsync<TicketDetails>().ConfigureAwait(false);
                IReadOnlyList<string> next = (await grid.ReadAsync<string>().ConfigureAwait(false)).ToList();
                return (ticket, next);
            },
            cancellationToken);

    public async Task<string> CreateAsync(NewTicket t, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<string>(
            new SpCommand("Ticket.usp_Ticket_Create", new
            {
                t.Title,
                t.Description,
                t.CategoryCode,
                t.Priority,
                t.Severity,
                t.AssetTag,
                t.ReportedByUserName,
                t.AssignedUserName,
            }),
            cancellationToken).ConfigureAwait(false)
        ?? throw new InvalidOperationException("Ticket.usp_Ticket_Create returned no number.");

    public Task UpdateAsync(string ticketNo, TicketFields f, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(
            new SpCommand("Ticket.usp_Ticket_Update", new
            {
                TicketNo = ticketNo,
                f.Title,
                f.Description,
                f.CategoryCode,
                f.Priority,
                f.Severity,
                f.AssetTag,
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken);

    public Task AssignAsync(string ticketNo, string? assignedUserName, string? remarks, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(
            new SpCommand("Ticket.usp_Ticket_Assign", new { TicketNo = ticketNo, AssignedUserName = assignedUserName, Remarks = remarks, ExpectedRowVer = expectedRowVersion }),
            cancellationToken);

    public Task ChangeStatusAsync(string ticketNo, string toStatus, bool canWork, bool onlyMine, string? remarks, string? resolution, string? rootCause, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        sp.QuerySingleOrDefaultAsync<string>(
            new SpCommand("Ticket.usp_Ticket_ChangeStatus", new
            {
                TicketNo = ticketNo,
                ToStatus = toStatus,
                CanWork = canWork,
                OnlyMine = onlyMine,
                Remarks = remarks,
                Resolution = resolution,
                RootCause = rootCause,
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken);

    public Task EscalateAsync(string ticketNo, string? remarks, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(new SpCommand("Ticket.usp_Ticket_Escalate", new { TicketNo = ticketNo, Remarks = remarks }), cancellationToken);

    public Task CommentAsync(string ticketNo, string body, bool isInternal, bool canWork, bool onlyMine, CancellationToken cancellationToken) =>
        sp.QuerySingleOrDefaultAsync<long>(
            new SpCommand("Ticket.usp_Ticket_Comment", new { TicketNo = ticketNo, Body = body, IsInternal = isInternal, CanWork = canWork, OnlyMine = onlyMine }),
            cancellationToken);

    public Task<TicketActivity> ActivityAsync(string ticketNo, bool onlyMine, bool includeInternal, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Ticket.usp_Ticket_Activity", new { TicketNo = ticketNo, OnlyMine = onlyMine, IncludeInternal = includeInternal }),
            async grid => new TicketActivity(
                (await grid.ReadAsync<TicketComment>().ConfigureAwait(false)).ToList(),
                (await grid.ReadAsync<TicketEvent>().ConfigureAwait(false)).ToList()),
            cancellationToken);

    public Task<TicketDashboard> DashboardAsync(CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Ticket.usp_Dashboard"),
            async grid => new TicketDashboard
            {
                Totals = await grid.ReadSingleAsync<TicketTotals>().ConfigureAwait(false),
                Trend = (await grid.ReadAsync<TicketDay>().ConfigureAwait(false)).ToList(),
                ByCategory = (await grid.ReadAsync<TicketCategoryCount>().ConfigureAwait(false)).ToList(),
            },
            cancellationToken);

    public async Task<int> EscalateDueAsync(int tenantId, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<int>(new SpCommand("Ticket.usp_Ticket_EscalateDue") { ActAsTenantId = tenantId, TimeoutSeconds = 120 }, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<JobTenant>> ListTenantsAsync(CancellationToken cancellationToken) =>
        await sp.QueryAsync<JobTenant>(new SpCommand("Maintenance.usp_Job_Tenants") { SystemScope = true }, cancellationToken).ConfigureAwait(false);
}
