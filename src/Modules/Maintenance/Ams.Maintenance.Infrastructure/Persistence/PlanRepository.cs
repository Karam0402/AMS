using Ams.Infrastructure.Data.Sql;
using Ams.Maintenance.Application.Abstractions;
using Ams.SharedKernel.Api;

namespace Ams.Maintenance.Infrastructure.Persistence;

internal sealed class PlanRepository(IStoredProcedureExecutor sp) : IPlanRepository
{
    public Task<PagedList<PlanListItem>> ListAsync(string? search, string? assetTag, bool includeInactive, int page, int pageSize, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Maintenance.usp_Plan_List", new { Search = search, AssetTag = assetTag, IncludeInactive = includeInactive, PageNumber = page, PageSize = pageSize }),
            async grid =>
            {
                var items = (await grid.ReadAsync<PlanListItem>().ConfigureAwait(false)).ToList();
                return new PagedList<PlanListItem>(items, page, pageSize, await grid.ReadSingleAsync<long>().ConfigureAwait(false));
            },
            cancellationToken);

    public Task<PlanDetails?> GetAsync(string code, CancellationToken cancellationToken) =>
        sp.QuerySingleOrDefaultAsync<PlanDetails>(new SpCommand("Maintenance.usp_Plan_Get", new { Code = code }), cancellationToken);

    public async Task<bool> SaveAsync(string code, PlanFields f, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<bool>(
            new SpCommand("Maintenance.usp_Plan_Save", new
            {
                Code = code,
                f.Name,
                f.AssetTag,
                f.Frequency,
                IntervalCount = (short)f.IntervalCount,
                StartDate = f.StartDate.ToDateTime(TimeOnly.MinValue),
                LeadDays = (short)f.LeadDays,
                f.Priority,
                f.AssignedUserName,
                f.EstimatedMinutes,
                f.EstimatedCost,
                f.Instructions,
                f.ChecklistJson,
                f.IsActive,
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<string>> GenerateDueAsync(string? planCode, int? actAsTenantId, CancellationToken cancellationToken) =>
        await sp.QueryAsync<string>(new SpCommand("Maintenance.usp_Plan_GenerateDue", new { PlanCode = planCode }) { ActAsTenantId = actAsTenantId, TimeoutSeconds = 120 }, cancellationToken).ConfigureAwait(false);
}
