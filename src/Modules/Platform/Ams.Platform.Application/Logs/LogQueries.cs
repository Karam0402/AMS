using Ams.Platform.Application.Abstractions;
using Ams.SharedKernel.Results;

namespace Ams.Platform.Application.Logs;

public interface ILogQueries
{
    /// <summary>Everything recorded for one user action, across API, database, audit, security and client logs.</summary>
    Task<Result<RequestTrace>> GetTraceAsync(string correlationId, CancellationToken cancellationToken);
}

public sealed class LogQueries(ILogQueryRepository repository) : ILogQueries
{
    public async Task<Result<RequestTrace>> GetTraceAsync(string correlationId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(correlationId) || correlationId.Length > 64 || !correlationId.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
        {
            return Error.Validation("INVALID_CORRELATION_ID", "The correlation ID is not valid.", "correlationId");
        }

        return await repository.GetTraceAsync(correlationId, cancellationToken).ConfigureAwait(false);
    }
}
