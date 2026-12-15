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
                return new RoleDetails
                {
                    Code = row.Code,
                    Name = row.Name,
                    Description = row.Description,
                    IsAdministrator = row.IsAdministrator,
                    IsSystem = row.IsSystem,
                    RowVersion = RowVersion.Encode(row.RowVer),
                    Permissions = permissions,
                    Users = users,
                };
            },
            cancellationToken);

    public async Task<bool> SaveAsync(string roleCode, string name, string? description, IReadOnlyList<string> permissionCodes, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<bool>(
            new SpCommand("Security.usp_Role_Save", new
            {
                RoleCode = roleCode,
                Name = name,
                Description = description,
                PermissionCodesJson = JsonSerializer.Serialize(permissionCodes),
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken).ConfigureAwait(false);

    public Task DeleteAsync(string roleCode, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(new SpCommand("Security.usp_Role_Delete", new { RoleCode = roleCode, ExpectedRowVer = expectedRowVersion }), cancellationToken);

    public Task<IReadOnlyList<PermissionInfo>> ListPermissionsAsync(CancellationToken cancellationToken) =>
        sp.QueryAsync<PermissionInfo>(new SpCommand("Security.usp_Permission_List"), cancellationToken);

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
