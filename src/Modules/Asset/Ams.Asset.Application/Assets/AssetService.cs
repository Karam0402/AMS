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

    /// <summary>One step (Allocate, Transfer, Return or Dispose) for many assets; each is saved or skipped on its own.</summary>
    Task<Result<BulkMoveResult>> MoveManyAsync(string action, BulkMoveAssetRequest request, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<MovementItem>>> HistoryAsync(string assetTag, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<AssigneeItem>>> AssigneesAsync(string? search, string? userNames, string? departmentCode, bool atMyLocation, CancellationToken cancellationToken);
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
            StatusCode = Upper(search.StatusCode),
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

        var created = await repository.RegisterAsync(tag, Normalize(request, "NEW"), cancellationToken).ConfigureAwait(false);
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

        await repository.UpdateAsync(tag, Normalize(request, null), expected, cancellationToken).ConfigureAwait(false);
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
            Upper(request.Condition), request.EffectiveDate, Clean(request.Remarks), request.DisposalMethod, request.DisposalValue,
            Upper(request.StatusCode), Upper(request.VendorCode),
            request.CcUserNames?.Select(Clean).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList() is { Count: > 0 } cc ? cc : null);
        await repository.MoveAsync(asset.AssetTag, move, expected, cancellationToken).ConfigureAwait(false);
        return await GetAsync(asset.AssetTag, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<BulkMoveResult>> MoveManyAsync(string action, BulkMoveAssetRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (action is not (AssetAction.Allocate or AssetAction.Transfer or AssetAction.Return or AssetAction.Dispose))
        {
            return Error.Validation("INVALID_BULK_ACTION", "Bulk action must be Allocate, Return, Transfer or Dispose.", "action");
        }

        // A tag that cannot exist is reported straight away; the rest go to the database in the order chosen.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var badTags = new List<BulkMoveItem>();
        var tags = new List<string>();
        foreach (var raw in request.AssetTags)
        {
            if (!AssetCodes.TryTag(raw, out var tag))
            {
                badTags.Add(new BulkMoveItem(tag, false, "ASSET_NOT_FOUND", "The asset does not exist.", null));
            }
            else if (seen.Add(tag))
            {
                tags.Add(tag);
            }
        }

        var move = new AssetMove(action, Clean(request.UserName), Upper(request.LocationCode), Upper(request.DepartmentCode), null,
            Upper(request.Condition), request.EffectiveDate, Clean(request.Remarks), request.DisposalMethod, request.DisposalValue,
            Upper(request.StatusCode), Upper(request.VendorCode),
            request.CcUserNames?.Select(Clean).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList() is { Count: > 0 } cc ? cc : null);
        IReadOnlyList<BulkMoveItem> saved = tags.Count == 0 ? [] : await repository.MoveManyAsync(tags, move, cancellationToken).ConfigureAwait(false);
        var items = saved.Concat(badTags).ToList();
        return new BulkMoveResult(items.Count(i => i.Ok), items.Count(i => !i.Ok), items);
    }

    public async Task<Result<IReadOnlyList<MovementItem>>> HistoryAsync(string assetTag, CancellationToken cancellationToken) =>
        AssetCodes.TryTag(assetTag, out var tag)
            ? Result<IReadOnlyList<MovementItem>>.Success(await repository.HistoryAsync(tag, cancellationToken).ConfigureAwait(false))
            : NotFound;

    public async Task<Result<IReadOnlyList<AssigneeItem>>> AssigneesAsync(string? search, string? userNames, string? departmentCode, bool atMyLocation, CancellationToken cancellationToken)
    {
        var term = Clean(search);
        if (term?.Length > 100)
        {
            return Error.Validation("SEARCH_TOO_LONG", "Search text can be at most 100 characters.", "search");
        }

        var department = Clean(departmentCode);
        if (department?.Length > 50)
        {
            return Error.Validation("DEPARTMENT_TOO_LONG", "Department code can be at most 50 characters.", "departmentCode");
        }

        var names = Clean(userNames)?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(50).ToList();
        return Result<IReadOnlyList<AssigneeItem>>.Success(await repository.AssigneesAsync(term, names, department, atMyLocation, cancellationToken).ConfigureAwait(false));
    }

    private static string? Clean(string? value) => AssetMasterService.Clean(value);

    private static string? Upper(string? value) => Clean(value)?.ToUpperInvariant();

    /// <summary>Trimmed text, upper-case codes and a distinct, upper-case list of linked asset tags.</summary>
    private static T Normalize<T>(T r, string? defaultCondition)
        where T : AssetFormRequest => r with
        {
            Name = r.Name.Trim(),
            CategoryCode = r.CategoryCode.Trim().ToUpperInvariant(),
            StatusCode = Upper(r.StatusCode),
            LocationCode = Upper(r.LocationCode),
            DepartmentCode = Upper(r.DepartmentCode),
            AssignedTo = Clean(r.AssignedTo),
            CwipInvoiceId = Clean(r.CwipInvoiceId),
            Condition = Upper(r.Condition) ?? defaultCondition,
            BrandCode = Upper(r.BrandCode),
            ModelCode = Upper(r.ModelCode),
            SerialNumber = Clean(r.SerialNumber),
            Description = Clean(r.Description),
            LinkedAssetTags = r.LinkedAssetTags?.Select(t => t.Trim().ToUpperInvariant()).Where(t => t.Length > 0).Distinct(StringComparer.Ordinal).ToList(),
            VendorCode = Upper(r.VendorCode),
            PurchaseOrderNo = Clean(r.PurchaseOrderNo),
            InvoiceNumber = Clean(r.InvoiceNumber),
            Remarks = Clean(r.Remarks),
            WarrantyVendorCode = Upper(r.WarrantyVendorCode),
            AmcVendorCode = Upper(r.AmcVendorCode),
        };
}
