using Ams.Infrastructure.Data.Sql;
using Ams.Platform.Application.Abstractions;

namespace Ams.Platform.Infrastructure.Persistence;

internal sealed class RetentionRepository(IStoredProcedureExecutor sp) : IRetentionRepository
{
    public async Task<IReadOnlyList<RetentionTenant>> ListTenantsAsync(CancellationToken cancellationToken) =>
        (await sp.QueryAsync<RetentionTenant>(new SpCommand("Logging.usp_Retention_Tenants") { SystemScope = true }, cancellationToken).ConfigureAwait(false)).ToList();

    public Task<RetentionSettings> GetSettingsAsync(int tenantId, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Logging.usp_Retention_Status") { ActAsTenantId = tenantId },
            grid => grid.ReadSingleAsync<RetentionSettings>(),
            cancellationToken);

    public Task<int> PurgeBatchAsync(int tenantId, string kind, DateOnly runDate, int batchSize, CancellationToken cancellationToken) =>
        sp.QuerySingleOrDefaultAsync<int>(
            new SpCommand("Logging.usp_Retention_Purge", new { Kind = kind, RunDate = runDate.ToDateTime(TimeOnly.MinValue), BatchSize = batchSize })
            { ActAsTenantId = tenantId, TimeoutSeconds = 300 },
            cancellationToken);

    public Task FinishAsync(int tenantId, DateOnly runDate, bool succeeded, string? errorMessage, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(
            new SpCommand("Logging.usp_Retention_Finish", new { RunDate = runDate.ToDateTime(TimeOnly.MinValue), Succeeded = succeeded, ErrorMessage = errorMessage })
            { ActAsTenantId = tenantId },
            cancellationToken);

    public Task<int> PurgeUnassignedBatchAsync(string kind, int batchSize, CancellationToken cancellationToken) =>
        sp.QuerySingleOrDefaultAsync<int>(
            new SpCommand("Logging.usp_Retention_PurgeUnassigned", new { Kind = kind, BatchSize = batchSize }) { SystemScope = true, TimeoutSeconds = 300 },
            cancellationToken);
}
