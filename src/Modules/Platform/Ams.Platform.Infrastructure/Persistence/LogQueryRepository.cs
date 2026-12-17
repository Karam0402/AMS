using Ams.Infrastructure.Data.Sql;
using Ams.Platform.Application.Abstractions;

namespace Ams.Platform.Infrastructure.Persistence;

internal sealed class LogQueryRepository(IStoredProcedureExecutor sp) : ILogQueryRepository
{
    public Task<RequestTrace> GetTraceAsync(string correlationId, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Logging.usp_Trace_GetByCorrelation", new { TraceCorrelationId = correlationId }),
            async grid => new RequestTrace(
                (await grid.ReadAsync<ApiCallTrace>().ConfigureAwait(false)).ToList(),
                (await grid.ReadAsync<DbCallTrace>().ConfigureAwait(false)).ToList(),
                (await grid.ReadAsync<AuditTrace>().ConfigureAwait(false)).ToList(),
                (await grid.ReadAsync<SecurityTrace>().ConfigureAwait(false)).ToList(),
                (await grid.ReadAsync<ClientTrace>().ConfigureAwait(false)).ToList()),
            cancellationToken);

    public async Task<IReadOnlyList<ApiLogRow>> ListApiLogsAsync(ApiLogFilter filter, DateTime fromUtc, DateTime toUtc, long? beforeId, int take, CancellationToken cancellationToken) =>
        (await sp.QueryAsync<ApiLogRow>(
            new SpCommand("Logging.usp_ApiLog_List", new
            {
                FromUtc = fromUtc,
                ToUtc = toUtc,
                FilterUserName = filter.UserName,
                filter.Endpoint,
                filter.MinStatus,
                filter.MaxStatus,
                filter.MinDurationMs,
                filter.FailedOnly,
                BeforeId = beforeId,
                PageSize = take,
            }),
            cancellationToken).ConfigureAwait(false)).ToList();

    public async Task<IReadOnlyList<DbLogRow>> ListDbLogsAsync(DbLogFilter filter, DateTime fromUtc, DateTime toUtc, long? beforeId, int take, CancellationToken cancellationToken) =>
        (await sp.QueryAsync<DbLogRow>(
            new SpCommand("Logging.usp_DbLog_List", new
            {
                FromUtc = fromUtc,
                ToUtc = toUtc,
                filter.ProcedureName,
                filter.MinDurationMs,
                filter.FailedOnly,
                BeforeId = beforeId,
                PageSize = take,
            }),
            cancellationToken).ConfigureAwait(false)).ToList();

    public async Task<IReadOnlyList<SecurityEventRow>> ListSecurityEventsAsync(SecurityEventFilter filter, DateTime fromUtc, DateTime toUtc, long? beforeId, int take, CancellationToken cancellationToken) =>
        (await sp.QueryAsync<SecurityEventRow>(
            new SpCommand("Logging.usp_SecurityEvent_List", new
            {
                FromUtc = fromUtc,
                ToUtc = toUtc,
                FilterUserName = filter.UserName,
                filter.EventType,
                filter.FailedOnly,
                BeforeId = beforeId,
                PageSize = take,
            }),
            cancellationToken).ConfigureAwait(false)).ToList();

    public async Task<IReadOnlyList<AuditRow>> ListAuditAsync(AuditFilter filter, DateTime fromUtc, DateTime toUtc, long? beforeId, int take, CancellationToken cancellationToken) =>
        (await sp.QueryAsync<AuditRow>(
            new SpCommand("Logging.usp_BusinessAudit_List", new
            {
                FromUtc = fromUtc,
                ToUtc = toUtc,
                FilterUserName = filter.UserName,
                filter.Module,
                filter.EntityType,
                filter.EntityId,
                filter.Action,
                filter.Search,
                BeforeId = beforeId,
                PageSize = take,
            }),
            cancellationToken).ConfigureAwait(false)).ToList();

    public async Task<IReadOnlyList<AuditRow>> EntityHistoryAsync(string module, string entityType, string entityId, long? beforeId, int take, CancellationToken cancellationToken) =>
        (await sp.QueryAsync<AuditRow>(
            new SpCommand("Logging.usp_BusinessAudit_EntityHistory", new
            {
                Module = module,
                EntityType = entityType,
                EntityId = entityId,
                BeforeId = beforeId,
                PageSize = take,
            }),
            cancellationToken).ConfigureAwait(false)).ToList();

    public Task<RetentionStatus> GetRetentionStatusAsync(CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Logging.usp_Retention_Status"),
            async grid => new RetentionStatus(
                await grid.ReadSingleAsync<RetentionSettings>().ConfigureAwait(false),
                (await grid.ReadAsync<RetentionRunInfo>().ConfigureAwait(false)).ToList()),
            cancellationToken);
}
