using Ams.Infrastructure.Data.Sql;
using Ams.Platform.Application.Abstractions;
using Ams.Platform.Domain.Tenants;

namespace Ams.Platform.Infrastructure.Persistence;

internal sealed class TenantRepository(IStoredProcedureExecutor sp) : ITenantRepository
{
    public Task<Tenant?> GetByCodeAsync(string code, CancellationToken cancellationToken) =>
        sp.QuerySingleOrDefaultAsync<Tenant>(new SpCommand("Core.usp_Tenant_GetByCode", new { Code = code }) { SystemScope = true }, cancellationToken);
}
