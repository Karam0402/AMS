using Ams.SharedKernel.Api;

namespace Ams.Audit.Application.Abstractions;

public interface ICampaignRepository
{
    Task<PagedList<CampaignListItem>> ListAsync(CampaignSearch search, int page, int pageSize, CancellationToken cancellationToken);

    Task<CampaignDetails?> GetAsync(string code, CancellationToken cancellationToken);

    Task<bool> SaveAsync(CampaignInput input, CancellationToken cancellationToken);

    Task ActAsync(string code, string action, string? remarks, bool canManage, bool canApprove, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    Task<PagedList<AuditItem>> ItemsAsync(string code, string filter, string? search, int page, int pageSize, CancellationToken cancellationToken);

    Task<AuditItem?> ItemAsync(string code, long itemId, CancellationToken cancellationToken);

    Task<ScanOutcome> ScanAsync(string code, ScanInput input, CancellationToken cancellationToken);

    Task SetItemAsync(string code, long itemId, ItemResultInput input, CancellationToken cancellationToken);

    Task ResolveAsync(string code, long itemId, string resolution, string? notes, string? assetTag, CancellationToken cancellationToken);

    Task<AuditDashboard> DashboardAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<AssetAuditHistoryItem>> AssetHistoryAsync(string assetTag, CancellationToken cancellationToken);
}
