using Ams.Asset.Application.Abstractions;
using Ams.Infrastructure.Data.Sql;
using Ams.SharedKernel.Api;

namespace Ams.Asset.Infrastructure.Persistence;

internal sealed class AssetRepository(IStoredProcedureExecutor sp) : IAssetRepository
{
    public Task<PagedList<AssetListItem>> SearchAsync(AssetSearch search, int page, int pageSize, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Asset.usp_Asset_Search", new
            {
                search.Search,
                search.CategoryCode,
                search.TypeCode,
                search.Status,
                search.LocationCode,
                search.DepartmentCode,
                search.AssignedUserName,
                search.VendorCode,
                search.WarrantyWithinDays,
                SortBy = search.SortBy ?? "Recent",
                PageNumber = page,
                PageSize = pageSize,
            }),
            async grid =>
            {
                var items = (await grid.ReadAsync<AssetListItem>().ConfigureAwait(false)).ToList();
                var total = await grid.ReadSingleAsync<long>().ConfigureAwait(false);
                return new PagedList<AssetListItem>(items, page, pageSize, total);
            },
            cancellationToken);

    public Task<AssetDetails?> GetAsync(string assetTag, CancellationToken cancellationToken) =>
        sp.QuerySingleOrDefaultAsync<AssetDetails>(new SpCommand("Asset.usp_Asset_Get", new { AssetTag = assetTag }), cancellationToken);

    public async Task<string> RegisterAsync(string? assetTag, AssetFields fields, string? locationCode, string? departmentCode, CancellationToken cancellationToken)
    {
        var parameters = FieldParameters(fields);
        parameters["AssetTag"] = assetTag;
        parameters["LocationCode"] = locationCode;
        parameters["DepartmentCode"] = departmentCode;
        var tag = await sp.QuerySingleOrDefaultAsync<string>(new SpCommand("Asset.usp_Asset_Register", parameters), cancellationToken).ConfigureAwait(false);
        return tag ?? throw new InvalidOperationException("Asset.usp_Asset_Register returned no asset tag.");
    }

    public Task UpdateAsync(string assetTag, AssetFields fields, byte[]? expectedRowVersion, CancellationToken cancellationToken)
    {
        var parameters = FieldParameters(fields);
        parameters["AssetTag"] = assetTag;
        parameters["ExpectedRowVer"] = expectedRowVersion;
        return sp.QuerySingleOrDefaultAsync<bool>(new SpCommand("Asset.usp_Asset_Update", parameters), cancellationToken);
    }

    public async Task<string> MoveAsync(string assetTag, AssetMove move, byte[]? expectedRowVersion, CancellationToken cancellationToken)
    {
        var status = await sp.QuerySingleOrDefaultAsync<string>(
            new SpCommand("Asset.usp_Asset_Move", new
            {
                AssetTag = assetTag,
                move.Action,
                move.ToUserName,
                move.ToLocationCode,
                move.ToDepartmentCode,
                move.ToStatus,
                move.Condition,
                EffectiveDate = ToDate(move.EffectiveDate),
                move.Remarks,
                move.DisposalMethod,
                move.DisposalValue,
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken).ConfigureAwait(false);
        return status ?? throw new InvalidOperationException("Asset.usp_Asset_Move returned no status.");
    }

    public Task<IReadOnlyList<MovementItem>> HistoryAsync(string assetTag, CancellationToken cancellationToken) =>
        sp.QueryAsync<MovementItem>(new SpCommand("Asset.usp_Asset_History", new { AssetTag = assetTag }), cancellationToken);

    private static Dictionary<string, object?> FieldParameters(AssetFields f) => new()
    {
        ["Name"] = f.Name,
        ["TypeCode"] = f.TypeCode,
        ["Classification"] = f.Classification,
        ["SerialNumber"] = f.SerialNumber,
        ["Manufacturer"] = f.Manufacturer,
        ["Model"] = f.Model,
        ["Description"] = f.Description,
        ["Condition"] = f.Condition,
        ["VendorCode"] = f.VendorCode,
        ["PurchaseDate"] = ToDate(f.PurchaseDate),
        ["PurchaseCost"] = f.PurchaseCost,
        ["CurrencyCode"] = f.CurrencyCode,
        ["InvoiceNumber"] = f.InvoiceNumber,
        ["PurchaseOrderNo"] = f.PurchaseOrderNo,
        ["WarrantyStart"] = ToDate(f.WarrantyStart),
        ["WarrantyExpiry"] = ToDate(f.WarrantyExpiry),
        ["WarrantyNotes"] = f.WarrantyNotes,
        ["ExtraJson"] = f.ExtraJson,
    };

    private static DateTime? ToDate(DateOnly? value) => value?.ToDateTime(TimeOnly.MinValue);
}
