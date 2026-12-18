using System.Text.Json;
using Ams.Infrastructure.Data.Sql;
using Ams.Platform.Application.Abstractions;
using Ams.SharedKernel.Api;

namespace Ams.Platform.Infrastructure.Persistence;

internal sealed class RoleRepository(IStoredProcedureExecutor sp) : IRoleRepository
{
    public Task<IReadOnlyList<RoleListItem>> ListAsync(CancellationToken cancellationToken) =>
        sp.QueryAsync<RoleListItem>(new SpCommand("Security.usp_Role_List"), cancellationToken);

    public Task<RoleDetails> GetAsync(string roleCode, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Security.usp_Role_Get", new { RoleCode = roleCode }),
            async grid =>
            {
                var row = await grid.ReadSingleAsync<RoleRow>().ConfigureAwait(false);
                var permissions = (await grid.ReadAsync<string>().ConfigureAwait(false)).ToList();
                var users = (await grid.ReadAsync<RoleMember>().ConfigureAwait(false)).ToList();
                var products = (await grid.ReadAsync<RoleProductRow>().ConfigureAwait(false))
                    .Select(p => new RoleProductLevel(p.ProductCode, p.Level)).ToList();
                return new RoleDetails
                {
                    Code = row.Code,
                    Name = row.Name,
                    Description = row.Description,
                    IsAdministrator = row.IsAdministrator,
                    IsSystem = row.IsSystem,
                    RowVersion = RowVersion.Encode(row.RowVer),
                    Permissions = permissions,
                    Products = products,
                    Users = users,
                };
            },
            cancellationToken);

    public async Task<bool> SaveAsync(string roleCode, string name, string? description, IReadOnlyList<string> permissionCodes, IReadOnlyList<RoleProductLevel>? products, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<bool>(
            new SpCommand("Security.usp_Role_Save", new
            {
                RoleCode = roleCode,
                Name = name,
                Description = description,
                PermissionCodesJson = JsonSerializer.Serialize(permissionCodes),
                ProductLevelsJson = products is null ? null : JsonSerializer.Serialize(products.Select(p => new { product = p.Product, level = p.Level })),
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken).ConfigureAwait(false);

    public Task DeleteAsync(string roleCode, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(new SpCommand("Security.usp_Role_Delete", new { RoleCode = roleCode, ExpectedRowVer = expectedRowVersion }), cancellationToken);

    public Task<IReadOnlyList<PermissionInfo>> ListPermissionsAsync(CancellationToken cancellationToken) =>
        sp.QueryAsync<PermissionInfo>(new SpCommand("Security.usp_Permission_List"), cancellationToken);

    public async Task<IReadOnlyList<ProductLevels>> ListProductLevelsAsync(CancellationToken cancellationToken)
    {
        var rows = await sp.QueryAsync<ProductLevelRow>(new SpCommand("Security.usp_ProductLevel_List"), cancellationToken).ConfigureAwait(false);
        return rows
            .GroupBy(r => r.ProductCode)
            .Select(g => new ProductLevels
            {
                Code = g.Key,
                Name = g.First().ProductName,
                Description = g.First().ProductDescription,
                Permissions = g.Where(r => r.PermissionCode is not null)
                    .Select(r => new ProductLevelPermission(r.PermissionCode!, r.Level ?? 1)).ToList(),
            })
            .ToList();
    }

    public Task<EffectiveAccess> GetEffectiveAccessAsync(Guid userPublicId, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Security.usp_User_EffectiveAccess", new { TargetPublicId = userPublicId }),
            async grid =>
            {
                var isAdmin = await grid.ReadSingleAsync<bool>().ConfigureAwait(false);
                var products = (await grid.ReadAsync<EffectiveProductAccess>().ConfigureAwait(false)).ToList();
                var extras = (await grid.ReadAsync<EffectiveExtraPermission>().ConfigureAwait(false)).ToList();
                return new EffectiveAccess { IsAdministrator = isAdmin, Products = products, ExtraPermissions = extras };
            },
            cancellationToken);

    private sealed class RoleProductRow
    {
        public string ProductCode { get; init; } = string.Empty;
        public byte Level { get; init; }
    }

    private sealed class ProductLevelRow
    {
        public string ProductCode { get; init; } = string.Empty;
        public string ProductName { get; init; } = string.Empty;
        public string? ProductDescription { get; init; }
        public int SortOrder { get; init; }
        public string? PermissionCode { get; init; }
        public byte? Level { get; init; }
    }

    private sealed class RoleRow
    {
        public string Code { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public string? Description { get; init; }
        public bool IsAdministrator { get; init; }
        public bool IsSystem { get; init; }
        public byte[] RowVer { get; init; } = [];
    }
}
