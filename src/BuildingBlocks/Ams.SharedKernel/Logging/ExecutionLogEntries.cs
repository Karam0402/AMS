namespace Ams.SharedKernel.Logging;

/// <summary>One API call, written to Logging.ApiExecutionLog.</summary>
public sealed record ApiExecutionLogEntry
{
    public int? TenantId { get; init; }
    public long? UserId { get; init; }
    public required string CorrelationId { get; init; }
    public required string ApiName { get; init; }
    public string? ApiIdentifier { get; init; }
    public int? ApiConfigVersion { get; init; }
    public string? Module { get; init; }
    public required string HttpMethod { get; init; }
    public required string Path { get; init; }
    public string? QueryString { get; init; }
    public DateTime RequestAt { get; init; }
    public DateTime ResponseAt { get; init; }
    public int DurationMs { get; init; }
    public int StatusCode { get; init; }
    public bool IsSuccess { get; init; }
    public string? RequestPayload { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }
    public string? ExceptionDetail { get; init; }
    public string? ClientIp { get; init; }
    public string? UserAgent { get; init; }
}

/// <summary>One stored procedure call, written to Logging.DbExecutionLog.</summary>
public sealed record DbExecutionLogEntry
{
    public int? TenantId { get; init; }
    public long? UserId { get; init; }
    public required string CorrelationId { get; init; }
    public required string ProcedureName { get; init; }
    public Guid OperationId { get; init; }
    public string? ApiIdentifier { get; init; }
    public string? Module { get; init; }
    public DateTime StartedAt { get; init; }
    public DateTime EndedAt { get; init; }
    public int DurationMs { get; init; }
    public int? RowsAffected { get; init; }
    public bool IsSuccess { get; init; }
    public int? SqlErrorNumber { get; init; }
    public string? ErrorMessage { get; init; }
}

/// <summary>
/// Non-blocking sink for execution logs. Implementations queue entries and write them in batches,
/// so logging never slows down or fails a business request.
/// </summary>
public interface IExecutionLogSink
{
    void Write(ApiExecutionLogEntry entry);

    void Write(DbExecutionLogEntry entry);
}
