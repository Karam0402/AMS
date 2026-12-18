using Ams.Asset.Application.Abstractions;
using Ams.Asset.Domain;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Results;

namespace Ams.Asset.Application.Masters;

public interface IAssetMasterService
{
    Task<Result<IReadOnlyList<CategoryItem>>> ListCategoriesAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<Result<MasterSaved>> SaveCategoryAsync(string code, SaveCategoryRequest request, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<AssetTypeItem>>> ListTypesAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<Result<MasterSaved>> SaveTypeAsync(string code, SaveAssetTypeRequest request, CancellationToken cancellationToken);

    Task<Result<PagedList<VendorItem>>> ListVendorsAsync(string? search, bool includeInactive, int page, int pageSize, CancellationToken cancellationToken);

    Task<Result<MasterSaved>> SaveVendorAsync(string code, SaveVendorRequest request, CancellationToken cancellationToken);
}

public sealed class AssetMasterService(IAssetMasterRepository repository) : IAssetMasterService
{
    private static readonly Error InvalidCode = Error.Validation("INVALID_CODE", "Codes use capital letters, digits and . _ / - (up to 50).", "code");
    private static readonly Error InvalidRowVersion = Error.Validation("INVALID_ROW_VERSION", "The row version is not valid. Reload and try again.", "rowVersion");

    public async Task<Result<IReadOnlyList<CategoryItem>>> ListCategoriesAsync(bool includeInactive, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<CategoryItem>>.Success(await repository.ListCategoriesAsync(includeInactive, cancellationToken).ConfigureAwait(false));

    public async Task<Result<MasterSaved>> SaveCategoryAsync(string code, SaveCategoryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!AssetCodes.TryCode(code, out var c))
        {
            return InvalidCode;
        }

        if (!TryRowVersion(request.RowVersion, out var expected))
        {
            return InvalidRowVersion;
        }

        var parent = string.IsNullOrWhiteSpace(request.ParentCode) ? null : request.ParentCode.Trim().ToUpperInvariant();
        var created = await repository.SaveCategoryAsync(c, request.Name.Trim(), parent, request.UsefulLifeMonths, Clean(request.Description), request.IsActive, expected, cancellationToken).ConfigureAwait(false);
        return new MasterSaved(c, created);
    }

    public async Task<Result<IReadOnlyList<AssetTypeItem>>> ListTypesAsync(bool includeInactive, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<AssetTypeItem>>.Success(await repository.ListTypesAsync(includeInactive, cancellationToken).ConfigureAwait(false));

    public async Task<Result<MasterSaved>> SaveTypeAsync(string code, SaveAssetTypeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!AssetCodes.TryCode(code, out var c))
        {
            return InvalidCode;
        }

        if (!TryRowVersion(request.RowVersion, out var expected))
        {
            return InvalidRowVersion;
        }

        var created = await repository.SaveTypeAsync(c, request.Name.Trim(), request.CategoryCode.Trim().ToUpperInvariant(), Clean(request.FormCode), Clean(request.Description), request.IsActive, expected, cancellationToken).ConfigureAwait(false);
        return new MasterSaved(c, created);
    }

    public async Task<Result<PagedList<VendorItem>>> ListVendorsAsync(string? search, bool includeInactive, int page, int pageSize, CancellationToken cancellationToken)
    {
        if (search?.Length > 100)
        {
            return Error.Validation("SEARCH_TOO_LONG", "Search text can be at most 100 characters.", "search");
        }

        return await repository.ListVendorsAsync(Clean(search), includeInactive, Math.Max(1, page), Math.Clamp(pageSize, 1, 500), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<MasterSaved>> SaveVendorAsync(string code, SaveVendorRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!AssetCodes.TryCode(code, out var c))
        {
            return InvalidCode;
        }

        if (!TryRowVersion(request.RowVersion, out var expected))
        {
            return InvalidRowVersion;
        }

        var fields = new VendorFields(
            request.Name.Trim(), Clean(request.ContactName), Clean(request.Email), Clean(request.Phone), Clean(request.TaxNumber),
            Clean(request.RegistrationNo2), Clean(request.RegistrationNo3), Clean(request.AddressLine1), Clean(request.AddressLine2),
            Clean(request.City), Clean(request.State), Clean(request.PostalCode), Clean(request.Country), request.Rating,
            request.IsCustomer, request.ShowInTicketReportedBy, request.CreateUser, request.Amount, Clean(request.LocationCode)?.ToUpperInvariant(),
            Clean(request.Notes), request.IsActive);
        var created = await repository.SaveVendorAsync(c, fields, expected, cancellationToken).ConfigureAwait(false);
        return new MasterSaved(c, created);
    }

    internal static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    internal static bool TryRowVersion(string? text, out byte[]? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (RowVersion.TryDecode(text, out var bytes))
        {
            value = bytes;
            return true;
        }

        return false;
    }
}
