using Ams.Asset.Application.Abstractions;
using Ams.Infrastructure.Data.Sql;
using Ams.SharedKernel.Api;

namespace Ams.Asset.Infrastructure.Persistence;

internal sealed class AssetMasterRepository(IStoredProcedureExecutor sp) : IAssetMasterRepository
{
    public Task<IReadOnlyList<CategoryItem>> ListCategoriesAsync(bool includeInactive, CancellationToken cancellationToken) =>
        sp.QueryAsync<CategoryItem>(new SpCommand("Asset.usp_Category_List", new { IncludeInactive = includeInactive }), cancellationToken);

    public async Task<bool> SaveCategoryAsync(string code, string name, string? parentCode, int? usefulLifeMonths, string? description, bool isActive, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<bool>(
            new SpCommand("Asset.usp_Category_Save", new
            {
                Code = code,
                Name = name,
                ParentCode = parentCode,
                UsefulLifeMonths = usefulLifeMonths,
                Description = description,
                IsActive = isActive,
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken).ConfigureAwait(false);

    public Task<IReadOnlyList<AssetTypeItem>> ListTypesAsync(bool includeInactive, CancellationToken cancellationToken) =>
        sp.QueryAsync<AssetTypeItem>(new SpCommand("Asset.usp_AssetType_List", new { IncludeInactive = includeInactive }), cancellationToken);

    public async Task<bool> SaveTypeAsync(string code, string name, string categoryCode, string? formCode, string? description, bool isActive, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<bool>(
            new SpCommand("Asset.usp_AssetType_Save", new
            {
                Code = code,
                Name = name,
                CategoryCode = categoryCode,
                FormCode = formCode,
                Description = description,
                IsActive = isActive,
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken).ConfigureAwait(false);

    public Task<PagedList<VendorItem>> ListVendorsAsync(string? search, bool includeInactive, int page, int pageSize, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Asset.usp_Vendor_List", new { Search = search, IncludeInactive = includeInactive, PageNumber = page, PageSize = pageSize }),
            async grid =>
            {
                var items = (await grid.ReadAsync<VendorItem>().ConfigureAwait(false)).ToList();
                var total = await grid.ReadSingleAsync<long>().ConfigureAwait(false);
                return new PagedList<VendorItem>(items, page, pageSize, total);
            },
            cancellationToken);

    public async Task<bool> SaveVendorAsync(string code, VendorFields fields, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<bool>(
            new SpCommand("Asset.usp_Vendor_Save", new
            {
                Code = code,
                fields.Name,
                fields.ContactName,
                fields.Email,
                fields.Phone,
                fields.TaxNumber,
                fields.RegistrationNo2,
                fields.RegistrationNo3,
                fields.AddressLine1,
                fields.AddressLine2,
                fields.City,
                fields.State,
                fields.PostalCode,
                fields.Country,
                fields.Rating,
                fields.IsCustomer,
                fields.ShowInTicketReportedBy,
                fields.CreateUser,
                fields.Amount,
                fields.LocationCode,
                fields.Notes,
                fields.IsActive,
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken).ConfigureAwait(false);
}
