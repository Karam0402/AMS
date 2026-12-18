using Ams.Infrastructure.Data.Sql;
using Ams.Platform.Application.Menus;

namespace Ams.Platform.Infrastructure.Persistence;

internal sealed class MenuRepository(IStoredProcedureExecutor sp) : IMenuRepository
{
    public Task<IReadOnlyList<MenuTreeRow>> TreeAsync(CancellationToken cancellationToken) =>
        sp.QueryAsync<MenuTreeRow>(new SpCommand("Core.usp_Menu_Tree"), cancellationToken);

    public Task<IReadOnlyList<MenuItem>> ListMenusAsync(CancellationToken cancellationToken) =>
        sp.QueryAsync<MenuItem>(new SpCommand("Core.usp_Menu_List"), cancellationToken);

    public async Task<bool> SaveMenuAsync(string code, SaveMenuRequest request, string permissionsJson, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<bool>(
            new SpCommand("Core.usp_Menu_Save", new
            {
                Code = code,
                request.Label,
                request.ParentCode,
                request.Route,
                request.Icon,
                request.SortOrder,
                request.ExactMatch,
                request.IsActive,
                PermissionsJson = permissionsJson,
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken).ConfigureAwait(false);

    public Task<IReadOnlyList<ProductItem>> ListProductsAsync(CancellationToken cancellationToken) =>
        sp.QueryAsync<ProductItem>(new SpCommand("Core.usp_Product_List"), cancellationToken);

    public async Task<bool> SaveProductAsync(string code, SaveProductRequest request, string menusJson, string tenantsJson, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<bool>(
            new SpCommand("Core.usp_Product_Save", new
            {
                Code = code,
                request.Name,
                request.Description,
                request.SortOrder,
                request.IsActive,
                MenuCodesJson = menusJson,
                TenantCodesJson = tenantsJson,
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken).ConfigureAwait(false);
}
