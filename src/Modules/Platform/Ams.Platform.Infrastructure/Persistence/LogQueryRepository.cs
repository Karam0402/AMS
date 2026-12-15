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
}
