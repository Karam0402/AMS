namespace Ams.Platform.Application.Abstractions;

public sealed class UserProfile
{
    public long UserId { get; init; }
    public Guid PublicId { get; init; }
    public required string UserName { get; init; }
    public required string DisplayName { get; init; }
    public string? Email { get; init; }
    public bool IsActive { get; init; }
    public DateTime? LastLoginAt { get; init; }
    public int TenantId { get; init; }
    public required string TenantCode { get; init; }
    public required string TenantName { get; init; }
    public IReadOnlyList<RoleSummary> Roles { get; init; } = [];
}

public sealed class RoleSummary
{
    public int RoleId { get; init; }
    public required string Code { get; init; }
    public required string Name { get; init; }
}

public sealed class UserListItem
{
    public long UserId { get; init; }
    public Guid PublicId { get; init; }
    public required string UserName { get; init; }
    public required string DisplayName { get; init; }
    public string? Email { get; init; }
    public bool IsActive { get; init; }
    public bool IsLockedOut { get; init; }
    public DateTime? LastLoginAt { get; init; }
}

public sealed record RequestTrace(
    IReadOnlyList<ApiCallTrace> ApiCalls,
    IReadOnlyList<DbCallTrace> DatabaseCalls,
    IReadOnlyList<AuditTrace> AuditEntries,
    IReadOnlyList<SecurityTrace> SecurityEvents,
    IReadOnlyList<ClientTrace> ClientLogs);

public sealed class ApiCallTrace
{
    public long ApiExecutionLogId { get; init; }
    public required string ApiName { get; init; }
    public string? ApiIdentifier { get; init; }
    public string? Module { get; init; }
    public required string HttpMethod { get; init; }
    public required string Path { get; init; }
    public short StatusCode { get; init; }
    public bool IsSuccess { get; init; }
    public int DurationMs { get; init; }
    public DateTime RequestAt { get; init; }
    public DateTime ResponseAt { get; init; }
    public long? UserId { get; init; }
    public string? RequestPayload { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }
}

public sealed class DbCallTrace
{
    public long DbExecutionLogId { get; init; }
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

public sealed class AuditTrace
{
    public long BusinessAuditLogId { get; init; }
    public required string Module { get; init; }
    public required string EntityType { get; init; }
    public required string EntityId { get; init; }
    public required string Action { get; init; }
    public string? ChangedFields { get; init; }
    public string? OldValues { get; init; }
    public string? NewValues { get; init; }
    public long? ChangedBy { get; init; }
    public DateTime ChangedAt { get; init; }
}

public sealed class SecurityTrace
{
    public long SecurityEventLogId { get; init; }
    public required string EventType { get; init; }
    public bool IsSuccess { get; init; }
    public long? UserId { get; init; }
    public string? UserName { get; init; }
    public string? Detail { get; init; }
    public DateTime OccurredAt { get; init; }
}

public sealed class ClientTrace
{
    public long ClientLogId { get; init; }
    public required string Level { get; init; }
    public required string Message { get; init; }
    public string? Url { get; init; }
    public DateTime OccurredAt { get; init; }
}
