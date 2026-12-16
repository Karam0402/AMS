using Ams.Audit.Application.Abstractions;
using Ams.Infrastructure.Data.Sql;
using Ams.SharedKernel.Api;

namespace Ams.Audit.Infrastructure.Persistence;

internal sealed class CampaignRepository(IStoredProcedureExecutor sp) : ICampaignRepository
{
    public Task<PagedList<CampaignListItem>> ListAsync(CampaignSearch s, int page, int pageSize, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("AssetAudit.usp_Campaign_List", new { s.Search, s.Status, s.OnlyMine, PageNumber = page, PageSize = pageSize }),
            async grid =>
            {
                var items = (await grid.ReadAsync<CampaignListItem>().ConfigureAwait(false)).ToList();
                return new PagedList<CampaignListItem>(items, page, pageSize, await grid.ReadSingleAsync<long>().ConfigureAwait(false));
            },
            cancellationToken);

    public Task<CampaignDetails?> GetAsync(string code, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("AssetAudit.usp_Campaign_Get", new { Code = code }),
            async grid =>
            {
                var campaign = await grid.ReadSingleOrDefaultAsync<CampaignDetails>().ConfigureAwait(false);
                var auditors = (await grid.ReadAsync<CampaignAuditor>().ConfigureAwait(false)).ToList();
                if (campaign is not null)
                {
                    campaign.Auditors = auditors;
                }

                return campaign;
            },
            cancellationToken);

    public async Task<bool> SaveAsync(CampaignInput c, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<bool>(
            new SpCommand("AssetAudit.usp_Campaign_Save", new
            {
                c.Code,
                c.Name,
                c.ScopeType,
                c.ScopeCode,
                c.ScopeTagsJson,
                PlannedStart = c.PlannedStart.ToDateTime(TimeOnly.MinValue),
                PlannedEnd = c.PlannedEnd.ToDateTime(TimeOnly.MinValue),
                c.Instructions,
                c.ChecklistJson,
                c.AuditorsJson,
                ExpectedRowVer = c.ExpectedRowVersion,
            }),
            cancellationToken).ConfigureAwait(false);

    public Task ActAsync(string code, string action, string? remarks, bool canManage, bool canApprove, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(
            new SpCommand("AssetAudit.usp_Campaign_Act", new { Code = code, Action = action, Remarks = remarks, CanManage = canManage, CanApprove = canApprove, ExpectedRowVer = expectedRowVersion })
            {
                TimeoutSeconds = 300,
            },
            cancellationToken);

    public Task<PagedList<AuditItem>> ItemsAsync(string code, string filter, string? search, int page, int pageSize, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("AssetAudit.usp_Item_List", new { Code = code, Filter = filter, Search = search, PageNumber = page, PageSize = pageSize }),
            async grid =>
            {
                var items = (await grid.ReadAsync<AuditItem>().ConfigureAwait(false)).ToList();
                return new PagedList<AuditItem>(items, page, pageSize, await grid.ReadSingleAsync<long>().ConfigureAwait(false));
            },
            cancellationToken);

    public async Task<AuditItem?> ItemAsync(string code, long itemId, CancellationToken cancellationToken)
    {
        // The list procedure is the one place that shapes an item; @ItemId narrows it to one.
        var all = await sp.QueryMultipleAsync(
            new SpCommand("AssetAudit.usp_Item_List", new { Code = code, ItemId = itemId }),
            async grid => (await grid.ReadAsync<AuditItem>().ConfigureAwait(false)).ToList(),
            cancellationToken).ConfigureAwait(false);
        return all.FirstOrDefault();
    }

    public async Task<ScanOutcome> ScanAsync(string code, ScanInput s, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<ScanOutcome>(
            new SpCommand("AssetAudit.usp_Item_Scan", new
            {
                Code = code,
                s.ScannedCode,
                s.Condition,
                s.LocationCode,
                s.FoundUserName,
                s.Notes,
                s.ChecklistJson,
                s.Description,
                s.ConfirmDuplicate,
                s.CanManage,
            }),
            cancellationToken).ConfigureAwait(false)
        ?? throw new InvalidOperationException("AssetAudit.usp_Item_Scan returned no outcome.");

    public Task SetItemAsync(string code, long itemId, ItemResultInput s, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(
            new SpCommand("AssetAudit.usp_Item_Set", new
            {
                Code = code,
                ItemId = itemId,
                s.Result,
                s.Condition,
                s.LocationCode,
                s.FoundUserName,
                s.Notes,
                s.ChecklistJson,
                s.CanManage,
            }),
            cancellationToken);

    public Task ResolveAsync(string code, long itemId, string resolution, string? notes, string? assetTag, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(
            new SpCommand("AssetAudit.usp_Item_Resolve", new { Code = code, ItemId = itemId, Resolution = resolution, Notes = notes, AssetTag = assetTag }),
            cancellationToken);

    public Task<AuditDashboard> DashboardAsync(CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("AssetAudit.usp_Dashboard"),
            async grid => new AuditDashboard
            {
                Totals = await grid.ReadSingleAsync<AuditTotals>().ConfigureAwait(false),
                Discrepancies = (await grid.ReadAsync<DiscrepancyCount>().ConfigureAwait(false)).ToList(),
                Active = (await grid.ReadAsync<ActiveCampaign>().ConfigureAwait(false)).ToList(),
            },
            cancellationToken);

    public async Task<IReadOnlyList<AssetAuditHistoryItem>> AssetHistoryAsync(string assetTag, CancellationToken cancellationToken) =>
        (await sp.QueryAsync<AssetAuditHistoryItem>(new SpCommand("AssetAudit.usp_Asset_History", new { AssetTag = assetTag }), cancellationToken).ConfigureAwait(false)).ToList();
}
