using Ams.Infrastructure.Data.Sql;
using Ams.Platform.Application.Abstractions;

namespace Ams.Platform.Infrastructure.Persistence;

internal sealed class TenantAdminRepository(IStoredProcedureExecutor sp) : ITenantAdminRepository
{
    public Task<IReadOnlyList<TenantSummary>> ListAsync(CancellationToken cancellationToken) =>
        sp.QueryAsync<TenantSummary>(new SpCommand("Core.usp_Tenant_List"), cancellationToken);

    public async Task<TenantUsage> GetUsageAsync(int tenantId, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<TenantUsage>(new SpCommand("Core.usp_Tenant_Usage") { ActAsTenantId = tenantId }, cancellationToken).ConfigureAwait(false)
        ?? new TenantUsage();

    public async Task<int> CreateAsync(string code, string name, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<int>(new SpCommand("Core.usp_Tenant_Create", new { Code = code, Name = name }), cancellationToken).ConfigureAwait(false);

    public Task ProvisionAsync(int tenantId, string adminUserName, string adminDisplayName, string? adminEmail, string passwordHash, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(
            new SpCommand("Security.usp_Tenant_Provision", new
            {
                AdminUserName = adminUserName,
                AdminDisplayName = adminDisplayName,
                AdminEmail = adminEmail,
                PasswordHash = passwordHash,
            })
            { ActAsTenantId = tenantId },
            cancellationToken);

    public Task SetStatusAsync(string code, byte status, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(new SpCommand("Core.usp_Tenant_SetStatus", new { Code = code, Status = status }), cancellationToken);
}
