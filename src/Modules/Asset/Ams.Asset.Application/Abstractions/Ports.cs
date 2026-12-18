using Ams.Asset.Application.Assets;
using Ams.SharedKernel.Api;

namespace Ams.Asset.Application.Abstractions;

public interface IAssetMasterRepository
{
    Task<IReadOnlyList<CategoryItem>> ListCategoriesAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<bool> SaveCategoryAsync(string code, string name, string? parentCode, int? usefulLifeMonths, string? description, bool isActive, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    Task<IReadOnlyList<AssetTypeItem>> ListTypesAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<bool> SaveTypeAsync(string code, string name, string categoryCode, string? formCode, string? description, bool isActive, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    Task<PagedList<VendorItem>> ListVendorsAsync(string? search, bool includeInactive, int page, int pageSize, CancellationToken cancellationToken);

    Task<bool> SaveVendorAsync(string code, VendorFields fields, byte[]? expectedRowVersion, CancellationToken cancellationToken);
}

public sealed record VendorFields(
    string Name, string? ContactName, string? Email, string? Phone, string? TaxNumber, string? RegistrationNo2, string? RegistrationNo3,
    string? AddressLine1, string? AddressLine2, string? City, string? State, string? PostalCode, string? Country, byte? Rating,
    bool IsCustomer, bool ShowInTicketReportedBy, bool CreateUser, decimal? Amount, string? LocationCode, string? Notes, bool IsActive);

public interface IAssetRepository
{
    Task<PagedList<AssetListItem>> SearchAsync(AssetSearch search, int page, int pageSize, CancellationToken cancellationToken);

    Task<AssetDetails?> GetAsync(string assetTag, CancellationToken cancellationToken);

    Task<string> RegisterAsync(string? assetTag, AssetFormRequest form, CancellationToken cancellationToken);

    Task UpdateAsync(string assetTag, AssetFormRequest form, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    Task<string> MoveAsync(string assetTag, AssetMove move, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    /// <summary>The same move for many assets, each saved on its own; one result per asset, in the order given.</summary>
    Task<IReadOnlyList<BulkMoveItem>> MoveManyAsync(IReadOnlyList<string> assetTags, AssetMove move, CancellationToken cancellationToken);

    Task<IReadOnlyList<MovementItem>> HistoryAsync(string assetTag, CancellationToken cancellationToken);

    /// <summary>Active users; with <paramref name="departmentCode"/>, only that department's users and users with no department.</summary>
    Task<IReadOnlyList<AssigneeItem>> AssigneesAsync(string? search, IReadOnlyList<string>? userNames, string? departmentCode, bool atMyLocation, CancellationToken cancellationToken);
}
