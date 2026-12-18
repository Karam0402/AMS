namespace Ams.Platform.Application.Abstractions;

/// <summary>A row with a keyset id: pages are read newest first, continuing below the last id seen.</summary>
public interface IKeysetRow
{
    long Id { get; }
}

/// <summary>One page of log rows. <see cref="NextCursor"/> is the id to pass as <c>before</c> for the next page, or null at the end.</summary>
public sealed record LogPage<T>(IReadOnlyList<T> Items, long? NextCursor, DateTime FromUtc, DateTime ToUtc);

/// <summary>Date range (UTC) and paging for the log lists. Missing dates mean the last 24 hours.</summary>
public sealed record LogWindow(DateTime? FromUtc, DateTime? ToUtc, long? Before, int? PageSize);

public sealed record ApiLogFilter(string? UserName, string? Endpoint, short? MinStatus, short? MaxStatus, int? MinDurationMs, bool FailedOnly);

public sealed record DbLogFilter(string? ProcedureName, int? MinDurationMs, bool FailedOnly);

public sealed record SecurityEventFilter(string? UserName, string? EventType, bool FailedOnly);

public sealed record AuditFilter(string? UserName, string? Module, string? EntityType, string? EntityId, string? Action, string? Search = null);

public sealed class ApiLogRow : IKeysetRow
{
    public long Id { get; init; }
    public DateTime RequestAt { get; init; }
    public long? UserId { get; init; }
    public string? UserName { get; init; }
    public required string HttpMethod { get; init; }
    public required string Path { get; init; }
    public required string ApiName { get; init; }
    public string? ApiIdentifier { get; init; }
    public string? Module { get; init; }
    public short StatusCode { get; init; }
    public bool IsSuccess { get; init; }
    public int DurationMs { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }
    public string? ClientIp { get; init; }
    public required string CorrelationId { get; init; }
}

public sealed class DbLogRow : IKeysetRow
{
    public long Id { get; init; }
    public DateTime StartedAt { get; init; }
    public long? UserId { get; init; }
    public string? UserName { get; init; }
    public required string ProcedureName { get; init; }
    public string? ApiIdentifier { get; init; }
    public string? Module { get; init; }
    public int DurationMs { get; init; }
    public int? RowsAffected { get; init; }
    public bool IsSuccess { get; init; }
    public int? SqlErrorNumber { get; init; }
    public string? ErrorMessage { get; init; }
    public required string CorrelationId { get; init; }
}

public sealed class SecurityEventRow : IKeysetRow
{
    public long Id { get; init; }
    public DateTime OccurredAt { get; init; }
    public long? UserId { get; init; }
    public string? UserName { get; init; }
    public required string EventType { get; init; }
    public bool IsSuccess { get; init; }
    public string? Detail { get; init; }
    public string? ClientIp { get; init; }
    public string? UserAgent { get; init; }
    public string? CorrelationId { get; init; }
}

public sealed class AuditRow : IKeysetRow
{
    public long Id { get; init; }
    public DateTime ChangedAt { get; init; }
    public long? UserId { get; init; }
    public string? UserName { get; init; }
    public required string Module { get; init; }
    public required string EntityType { get; init; }
    public required string EntityId { get; init; }
    public required string Action { get; init; }
    public string? ChangedFields { get; init; }
    public string? OldValues { get; init; }
    public string? NewValues { get; init; }
    public string? CorrelationId { get; init; }
}

public sealed class RetentionSettings
{
    public required string TimeZone { get; init; }
    public int ApiLogRetentionDays { get; init; }
    public int SecurityLogRetentionDays { get; init; }
    public int AuditRetentionDays { get; init; }
    public DateTime? LastRunDate { get; init; }
}

public sealed class RetentionRunInfo
{
    public DateTime RunDate { get; init; }
    public DateTime StartedAt { get; init; }
    public DateTime? EndedAt { get; init; }
    public long ApiRows { get; init; }
    public long DbRows { get; init; }
    public long ClientRows { get; init; }
    public long SecurityRows { get; init; }
    public long AuditRows { get; init; }
    public required string Status { get; init; }
    public string? ErrorMessage { get; init; }
}

/// <summary>What the Logs screen shows about clean-up: the periods in force and the last two weeks of runs.</summary>
public sealed record RetentionStatus(RetentionSettings Settings, IReadOnlyList<RetentionRunInfo> RecentRuns);

public sealed record RetentionTenant(int TenantId, string Code);
