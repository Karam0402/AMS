using System.Text.Json;
using Ams.Asset.Application.Abstractions;
using Ams.Asset.Application.Assets;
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
                search.StatusCode,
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

    public async Task<string> RegisterAsync(string? assetTag, AssetFormRequest form, CancellationToken cancellationToken)
    {
        var parameters = FormParameters(form);
        parameters["AssetTag"] = assetTag;
        var tag = await sp.QuerySingleOrDefaultAsync<string>(new SpCommand("Asset.usp_Asset_Register", parameters), cancellationToken).ConfigureAwait(false);
        return tag ?? throw new InvalidOperationException("Asset.usp_Asset_Register returned no asset tag.");
    }

    public Task UpdateAsync(string assetTag, AssetFormRequest form, byte[]? expectedRowVersion, CancellationToken cancellationToken)
    {
        var parameters = FormParameters(form);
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
                move.ToStatusCode,
                move.VendorCode,
                CcUserNames = move.CcUserNames is null ? null : JsonSerializer.Serialize(move.CcUserNames),
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken).ConfigureAwait(false);
        return status ?? throw new InvalidOperationException("Asset.usp_Asset_Move returned no status.");
    }

    public Task<IReadOnlyList<BulkMoveItem>> MoveManyAsync(IReadOnlyList<string> assetTags, AssetMove move, CancellationToken cancellationToken) =>
        sp.QueryAsync<BulkMoveItem>(
            new SpCommand("Asset.usp_Asset_MoveBulk", new
            {
                AssetTags = JsonSerializer.Serialize(assetTags),
                move.Action,
                move.ToUserName,
                move.ToLocationCode,
                move.ToDepartmentCode,
                move.Condition,
                EffectiveDate = ToDate(move.EffectiveDate),
                move.Remarks,
                move.DisposalMethod,
                move.DisposalValue,
                move.ToStatusCode,
                move.VendorCode,
                CcUserNames = move.CcUserNames is null ? null : JsonSerializer.Serialize(move.CcUserNames),
            }),
            cancellationToken);

    public Task<IReadOnlyList<MovementItem>> HistoryAsync(string assetTag, CancellationToken cancellationToken) =>
        sp.QueryAsync<MovementItem>(new SpCommand("Asset.usp_Asset_History", new { AssetTag = assetTag }), cancellationToken);

    public Task<IReadOnlyList<AssigneeItem>> AssigneesAsync(string? search, IReadOnlyList<string>? userNames, string? departmentCode, bool atMyLocation, CancellationToken cancellationToken) =>
        sp.QueryAsync<AssigneeItem>(
            new SpCommand("Asset.usp_Assignee_Search", new { Search = search, UserNames = userNames is null ? null : JsonSerializer.Serialize(userNames), DepartmentCode = departmentCode, AtMyLocation = atMyLocation }),
            cancellationToken);

    private static Dictionary<string, object?> FormParameters(AssetFormRequest f) => new()
    {
        ["Name"] = f.Name,
        ["CategoryCode"] = f.CategoryCode,
        ["StatusCode"] = f.StatusCode,
        ["LocationCode"] = f.LocationCode,
        ["DepartmentCode"] = f.DepartmentCode,
        ["AssignedUserName"] = f.AssignedTo,
        ["Latitude"] = f.Latitude,
        ["Longitude"] = f.Longitude,
        ["CwipInvoiceId"] = f.CwipInvoiceId,
        ["Condition"] = f.Condition,
        ["BrandCode"] = f.BrandCode,
        ["ModelCode"] = f.ModelCode,
        ["SerialNumber"] = f.SerialNumber,
        ["Description"] = f.Description,
        ["LinkedAssetTags"] = f.LinkedAssetTags is null ? null : JsonSerializer.Serialize(f.LinkedAssetTags),
        ["VendorCode"] = f.VendorCode,
        ["PurchaseOrderNo"] = f.PurchaseOrderNo,
        ["InvoiceNumber"] = f.InvoiceNumber,
        ["InvoiceDate"] = ToDate(f.InvoiceDate),
        ["PurchaseDate"] = ToDate(f.PurchaseDate),
        ["PurchaseCost"] = f.PurchaseCost,
        ["CapitalizationPrice"] = f.CapitalizationPrice,
        ["CapitalizationDate"] = ToDate(f.CapitalizationDate),
        ["EndOfLife"] = ToDate(f.EndOfLife),
        ["DepreciationPercent"] = f.DepreciationPercent,
        ["AccumulatedDepreciation"] = f.AccumulatedDepreciation,
        ["ScrapValue"] = f.ScrapValue,
        ["IncomeTaxDepreciationPercent"] = f.IncomeTaxDepreciationPercent,
        ["Remarks"] = f.Remarks,
        ["WarrantyVendorCode"] = f.WarrantyVendorCode,
        ["AmcVendorCode"] = f.AmcVendorCode,
        ["WarrantyStart"] = ToDate(f.WarrantyStart),
        ["WarrantyExpiry"] = ToDate(f.WarrantyExpiry),
        ["AmcStart"] = ToDate(f.AmcStart),
        ["AmcEnd"] = ToDate(f.AmcEnd),
        ["InsuranceStart"] = ToDate(f.InsuranceStart),
        ["InsuranceEnd"] = ToDate(f.InsuranceEnd),
    };

    private static DateTime? ToDate(DateOnly? value) => value?.ToDateTime(TimeOnly.MinValue);
}
