namespace Ams.Platform.Application.Abstractions;

public sealed class UserProfile
{
    public long UserId { get; init; }
    public Guid PublicId { get; init; }
    public required string UserName { get; init; }
    public required string DisplayName { get; init; }
    public string? Email { get; init; }
    public string? Phone { get; init; }
    public bool IsActive { get; init; }
    public DateTime? LastLoginAt { get; init; }
    public bool MustChangePassword { get; init; }
    public int TenantId { get; init; }
    public required string TenantCode { get; init; }
    public required string TenantName { get; init; }

    /// <summary>Effective language: the user's own, otherwise the organisation's.</summary>
    public string LanguageCode { get; init; } = "en";

    /// <summary>Effective currency: the user's own, otherwise the organisation's.</summary>
    public string? CurrencyCode { get; init; }

    /// <summary>Effective time zone: the user's own, otherwise the organisation's.</summary>
    public string? TimeZone { get; init; }

    /// <summary>The screen to open after sign-in, such as /assets. Null for the usual home.</summary>
    public string? DefaultScreen { get; init; }

    /// <summary>The user's primary location (active), offered by default when adding an asset.</summary>
    public string? LocationCode { get; init; }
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
    public Guid PublicId { get; init; }
    public required string UserName { get; init; }
    public required string DisplayName { get; init; }
    public string? Email { get; init; }
    public bool IsActive { get; init; }
    public bool IsLockedOut { get; init; }
    public bool MustChangePassword { get; init; }
    public DateTime? LastLoginAt { get; init; }
    public string? DepartmentCode { get; init; }
    public string? DepartmentName { get; init; }

    /// <summary>Role names, comma separated, for the list.</summary>
    public string? Roles { get; init; }
}

/// <summary>Filters for the user list. Status is active, inactive or locked.</summary>
public sealed record UserListFilter(string? Search, string? RoleCode, string? Status, string? DepartmentCode);

public sealed class UserDetails
{
    public Guid PublicId { get; init; }
    public required string UserName { get; init; }
    public required string DisplayName { get; init; }
    public string? Email { get; init; }
    public string? Phone { get; init; }
    public bool IsActive { get; init; }
    public DateTime? LastLoginAt { get; init; }
    public bool IsLockedOut { get; init; }
    public DateTime? LockoutEndUtc { get; init; }
    public bool MustChangePassword { get; init; }
    public DateTime? PasswordChangedAt { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? ModifiedAt { get; init; }
    public string? DepartmentCode { get; init; }
    public string? DepartmentName { get; init; }
    public string? LocationCode { get; init; }
    public string? LocationName { get; init; }
    public string? ReportingManagerUserName { get; init; }
    public string? ReportingManagerName { get; init; }
    public string? ReportingManagerEmail { get; init; }

    /// <summary>The user's own language, currency and time zone; null means the organisation's value applies.</summary>
    public string? LanguageCode { get; init; }
    public string? CurrencyCode { get; init; }
    public string? TimeZone { get; init; }
    public string? DefaultScreen { get; init; }

    /// <summary>The organisation's values, used when the user has none of their own.</summary>
    public string OrganizationLanguageCode { get; init; } = "en";
    public string? OrganizationCurrencyCode { get; init; }
    public string? OrganizationTimeZone { get; init; }
    public required string RowVersion { get; init; }
    public IReadOnlyList<RoleRef> Roles { get; init; } = [];
}

public sealed record RoleRef(string Code, string Name);

/// <summary>Who a user reports to and their own settings. Language, currency and time zone left null use the organisation's.</summary>
public sealed record UserPreferences(string? ReportingManagerUserName, string? LanguageCode, string? CurrencyCode, string? TimeZone, string? DefaultScreen);

public sealed record NewUser(string UserName, string DisplayName, string? Email, string? Phone, string? DepartmentCode, string? LocationCode, IReadOnlyList<string> RoleCodes, UserPreferences Preferences);

public sealed record UserChanges(string DisplayName, string? Email, string? Phone, string? DepartmentCode, string? LocationCode, bool IsActive, UserPreferences Preferences);

public sealed class PasswordState
{
    public required string UserName { get; init; }
    public string? PasswordHash { get; init; }
    public bool MustChangePassword { get; init; }
    public int PasswordMinLength { get; init; }
    public IReadOnlyList<string> RecentHashes { get; init; } = [];
}

public sealed class SessionInfo
{
    public Guid SessionId { get; init; }
    public DateTime StartedAt { get; init; }
    public DateTime LastUsedAt { get; init; }
    public DateTime ExpiresAt { get; init; }
    public string? ClientIp { get; init; }
    public string? UserAgent { get; init; }

    /// <summary>True for the session the request came from.</summary>
    public bool IsCurrent { get; set; }
}

public sealed class RoleListItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public string? Description { get; init; }
    public bool IsAdministrator { get; init; }
    public bool IsSystem { get; init; }
    public int UserCount { get; init; }
    public int PermissionCount { get; init; }

    /// <summary>The role's product levels, "ASSET:2,AUDIT:1" (1 View, 2 Use, 3 Manage, 4 Full).</summary>
    public string? ProductLevels { get; init; }
}

public sealed class RoleDetails
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public string? Description { get; init; }
    public bool IsAdministrator { get; init; }
    public bool IsSystem { get; init; }
    public required string RowVersion { get; init; }
    /// <summary>Permissions given one by one, on top of the product levels.</summary>
    public IReadOnlyList<string> Permissions { get; init; } = [];
    public IReadOnlyList<RoleProductLevel> Products { get; init; } = [];
    public IReadOnlyList<RoleMember> Users { get; init; } = [];
}

public sealed record RoleMember(Guid PublicId, string UserName, string DisplayName, bool IsActive);

public sealed record PermissionInfo(string Code, string Module, string Description);

/// <summary>A role's level in a product: 1 View, 2 Use, 3 Manage, 4 Full.</summary>
public sealed record RoleProductLevel(string Product, int Level);

/// <summary>A product the organisation has, with the permissions each level gives.</summary>
public sealed class ProductLevels
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public string? Description { get; init; }
    /// <summary>Each permission with the lowest level that gives it.</summary>
    public IReadOnlyList<ProductLevelPermission> Permissions { get; init; } = [];
}

public sealed record ProductLevelPermission(string Code, int Level);

/// <summary>A user's access once their roles are combined: for each product the highest level wins.</summary>
public sealed class EffectiveAccess
{
    public bool IsAdministrator { get; init; }
    public IReadOnlyList<EffectiveProductAccess> Products { get; init; } = [];
    public IReadOnlyList<EffectiveExtraPermission> ExtraPermissions { get; init; } = [];
}

public sealed record EffectiveProductAccess(string ProductCode, string ProductName, int Level, string? FromRoles);

public sealed record EffectiveExtraPermission(string PermissionCode, string Description, string? FromRoles);

/// <summary>Tenant settings that can be changed.</summary>
public sealed record TenantSettingsValues(
    string TimeZone,
    string DateFormat,
    string CurrencyCode,
    int PasswordMinLength,
    int PasswordHistoryCount,
    int MaxFailedAttempts,
    int LockoutMinutes,
    int ApiLogRetentionDays,
    int SecurityLogRetentionDays,
    int AuditRetentionDays,
    string LanguageCode = "en");

public sealed record TenantSettings(TenantSettingsValues Values, string RowVersion);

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
