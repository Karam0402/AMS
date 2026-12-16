using System.Text.Json;
using Ams.Asset.Application.Abstractions;
using Ams.Asset.Application.Masters;
using Ams.Asset.Domain;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Results;

namespace Ams.Asset.Application.Assets;

public interface IAssetService
{
    Task<Result<PagedList<AssetListItem>>> SearchAsync(AssetSearch search, int page, int pageSize, CancellationToken cancellationToken);

    Task<Result<AssetDetails>> GetAsync(string assetTag, CancellationToken cancellationToken);

    Task<bool> ExistsAsync(string assetTag, CancellationToken cancellationToken);

    Task<Result<AssetDetails>> RegisterAsync(RegisterAssetRequest request, CancellationToken cancellationToken);

    Task<Result<AssetDetails>> UpdateAsync(string assetTag, UpdateAssetRequest request, CancellationToken cancellationToken);

    Task<Result<AssetDetails>> MoveAsync(string assetTag, string action, MoveAssetRequest request, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<MovementItem>>> HistoryAsync(string assetTag, CancellationToken cancellationToken);
}

public sealed class AssetService(IAssetRepository repository) : IAssetService
{
    private static readonly Error NotFound = Error.NotFound("ASSET_NOT_FOUND", "The asset does not exist.");

    public async Task<Result<PagedList<AssetListItem>>> SearchAsync(AssetSearch search, int page, int pageSize, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        if (search.Search?.Length > 100)
        {
            return Error.Validation("SEARCH_TOO_LONG", "Search text can be at most 100 characters.", "search");
        }

        if (search.Status is not null && !AssetStatus.All.Contains(search.Status))
        {
            return Error.Validation("INVALID_STATUS", $"Status must be one of: {string.Join(", ", AssetStatus.All)}.", "status");
        }

        if (search.WarrantyWithinDays is < 0 or > 3650)
        {
            return Error.Validation("INVALID_WARRANTY_DAYS", "Warranty days must be between 0 and 3650.", "warrantyWithinDays");
        }

        var clean = search with
        {
            Search = AssetMasterService.Clean(search.Search),
            CategoryCode = Upper(search.CategoryCode),
            TypeCode = Upper(search.TypeCode),
            LocationCode = Upper(search.LocationCode),
            DepartmentCode = Upper(search.DepartmentCode),
            VendorCode = Upper(search.VendorCode),
            AssignedUserName = AssetMasterService.Clean(search.AssignedUserName),
            SortBy = search.SortBy is "Name" or "Tag" or "Warranty" ? search.SortBy : "Recent",
        };
        return await repository.SearchAsync(clean, Math.Max(1, page), Math.Clamp(pageSize, 1, 500), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<AssetDetails>> GetAsync(string assetTag, CancellationToken cancellationToken)
    {
        if (!AssetCodes.TryTag(assetTag, out var tag))
        {
            return NotFound;
        }

        var asset = await repository.GetAsync(tag, cancellationToken).ConfigureAwait(false);
        if (asset is null)
        {
            return NotFound;
        }

        asset.AllowedActions = AssetLifecycle.AllowedActions(asset.Status);
        asset.StatusTargets = AssetLifecycle.StatusChangeTargets(asset.Status, asset.AssignedUserName is not null);
        return asset;
    }

    public async Task<bool> ExistsAsync(string assetTag, CancellationToken cancellationToken) =>
        AssetCodes.TryTag(assetTag, out var tag) && await repository.GetAsync(tag, cancellationToken).ConfigureAwait(false) is not null;

    public async Task<Result<AssetDetails>> RegisterAsync(RegisterAssetRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        string? tag = null;
        if (!string.IsNullOrWhiteSpace(request.AssetTag))
        {
            AssetCodes.TryTag(request.AssetTag, out var t);
            tag = t;
        }

        var fields = new AssetFields(
            request.Name.Trim(), request.TypeCode.Trim().ToUpperInvariant(), request.Classification ?? "Fixed", Clean(request.SerialNumber),
            Clean(request.Manufacturer), Clean(request.Model), Clean(request.Description), request.Condition ?? "New", Upper(request.VendorCode),
            request.PurchaseDate, request.PurchaseCost, Upper(request.CurrencyCode), Clean(request.InvoiceNumber), Clean(request.PurchaseOrderNo),
            request.WarrantyStart, request.WarrantyExpiry, Clean(request.WarrantyNotes), ToJson(request.CustomFields));
        var created = await repository.RegisterAsync(tag, fields, Upper(request.LocationCode), Upper(request.DepartmentCode), cancellationToken).ConfigureAwait(false);
        return await GetAsync(created, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<AssetDetails>> UpdateAsync(string assetTag, UpdateAssetRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!AssetCodes.TryTag(assetTag, out var tag))
        {
            return NotFound;
        }

        if (!AssetMasterService.TryRowVersion(request.RowVersion, out var expected))
        {
            return Error.Validation("INVALID_ROW_VERSION", "The row version is not valid. Reload and try again.", "rowVersion");
        }

        var fields = new AssetFields(
            request.Name.Trim(), request.TypeCode.Trim().ToUpperInvariant(), request.Classification ?? "Fixed", Clean(request.SerialNumber),
            Clean(request.Manufacturer), Clean(request.Model), Clean(request.Description), request.Condition ?? "Good", Upper(request.VendorCode),
            request.PurchaseDate, request.PurchaseCost, Upper(request.CurrencyCode), Clean(request.InvoiceNumber), Clean(request.PurchaseOrderNo),
            request.WarrantyStart, request.WarrantyExpiry, Clean(request.WarrantyNotes), ToJson(request.CustomFields));
        await repository.UpdateAsync(tag, fields, expected, cancellationToken).ConfigureAwait(false);
        return await GetAsync(tag, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<AssetDetails>> MoveAsync(string assetTag, string action, MoveAssetRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var current = await GetAsync(assetTag, cancellationToken).ConfigureAwait(false);
        if (current.IsFailure)
        {
            return current;
        }

        var asset = current.Value;
        var problem = AssetLifecycle.Check(asset.Status, action, request.Status, asset.AssignedUserName is not null);
        if (problem is not null)
        {
            return Error.Conflict("INVALID_TRANSITION", problem);
        }

        if (!AssetMasterService.TryRowVersion(request.RowVersion, out var expected))
        {
            return Error.Validation("INVALID_ROW_VERSION", "The row version is not valid. Reload and try again.", "rowVersion");
        }

        var move = new AssetMove(action, Clean(request.UserName), Upper(request.LocationCode), Upper(request.DepartmentCode), request.Status,
            request.Condition, request.EffectiveDate, Clean(request.Remarks), request.DisposalMethod, request.DisposalValue);
        await repository.MoveAsync(asset.AssetTag, move, expected, cancellationToken).ConfigureAwait(false);
        return await GetAsync(asset.AssetTag, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<MovementItem>>> HistoryAsync(string assetTag, CancellationToken cancellationToken) =>
        AssetCodes.TryTag(assetTag, out var tag)
            ? Result<IReadOnlyList<MovementItem>>.Success(await repository.HistoryAsync(tag, cancellationToken).ConfigureAwait(false))
            : NotFound;

    private static string? Clean(string? value) => AssetMasterService.Clean(value);

    private static string? Upper(string? value) => Clean(value)?.ToUpperInvariant();

    private static string? ToJson(JsonElement? value) =>
        value is { ValueKind: JsonValueKind.Object } v ? v.GetRawText() : null;
}
