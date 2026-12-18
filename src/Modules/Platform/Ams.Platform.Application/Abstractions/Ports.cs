using Ams.Platform.Application.Organization;
using Ams.Platform.Domain.Tenants;
using Ams.Platform.Domain.Users;
using Ams.SharedKernel.Api;

namespace Ams.Platform.Application.Abstractions;

public interface ITenantRepository
{
    /// <summary>Resolves a tenant by code. Runs before a tenant context exists.</summary>
    Task<Tenant?> GetByCodeAsync(string code, CancellationToken cancellationToken);
}

public interface IUserRepository
{
    Task<UserAccount?> GetForLoginAsync(string normalizedUserName, CancellationToken cancellationToken);

    Task<LoginAttemptOutcome> RecordLoginResultAsync(long userId, bool succeeded, int maxFailedAttempts, int lockoutMinutes, string? newPasswordHash, CancellationToken cancellationToken);

    Task<UserProfile?> GetProfileAsync(long userId, CancellationToken cancellationToken);

    Task<IReadOnlySet<string>> GetPermissionsAsync(long userId, CancellationToken cancellationToken);

    Task<PagedList<UserListItem>> ListAsync(UserListFilter filter, int page, int pageSize, CancellationToken cancellationToken);

    Task<UserDetails> GetAsync(Guid publicId, CancellationToken cancellationToken);

    Task<Guid> CreateAsync(NewUser user, string passwordHash, CancellationToken cancellationToken);

    /// <summary>Saves the user's details. Returns true when this call deactivated the user.</summary>
    Task<bool> UpdateAsync(Guid publicId, UserChanges changes, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    Task SetRolesAsync(Guid publicId, IReadOnlyList<string> roleCodes, CancellationToken cancellationToken);

    Task ResetPasswordAsync(Guid publicId, string passwordHash, CancellationToken cancellationToken);

    Task UnlockAsync(Guid publicId, CancellationToken cancellationToken);

    Task<PasswordState?> GetPasswordStateAsync(long userId, CancellationToken cancellationToken);

    /// <summary>Changes the caller's password and ends their other sessions, keeping <paramref name="keepSessionId"/>.</summary>
    Task ChangePasswordAsync(string newPasswordHash, Guid? keepSessionId, CancellationToken cancellationToken);

    /// <summary>Active sessions of a user, or of the caller when <paramref name="publicId"/> is null.</summary>
    Task<IReadOnlyList<SessionInfo>> ListSessionsAsync(Guid? publicId, CancellationToken cancellationToken);

    /// <summary>Ends one session, or all when <paramref name="sessionId"/> is null. Returns the number of tokens revoked.</summary>
    Task<int> RevokeSessionsAsync(Guid? publicId, Guid? sessionId, CancellationToken cancellationToken);
}

public interface IRoleRepository
{
    Task<IReadOnlyList<RoleListItem>> ListAsync(CancellationToken cancellationToken);

    Task<RoleDetails> GetAsync(string roleCode, CancellationToken cancellationToken);

    /// <summary>Creates or updates a role. Returns true when it was created.</summary>
    Task<bool> SaveAsync(string roleCode, string name, string? description, IReadOnlyList<string> permissionCodes, IReadOnlyList<RoleProductLevel>? products, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    Task DeleteAsync(string roleCode, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    Task<IReadOnlyList<PermissionInfo>> ListPermissionsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ProductLevels>> ListProductLevelsAsync(CancellationToken cancellationToken);

    Task<EffectiveAccess> GetEffectiveAccessAsync(Guid userPublicId, CancellationToken cancellationToken);
}

public interface IOrganizationRepository
{
    Task<IReadOnlyList<OrganizationItem>> ListOrganizationsAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<PagedList<TreeTableRow>> TableAsync(TreeMaster master, string? search, bool includeInactive, int page, int pageSize, string sortBy, bool sortDesc, CancellationToken cancellationToken);

    Task<IReadOnlyList<StatusTypeItem>> ListStatusTypesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<StatusItem>> ListStatusesAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<bool> SaveStatusAsync(string code, SaveStatusRequest request, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    Task<IReadOnlyList<BrandItem>> ListBrandsAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<bool> SaveBrandAsync(string code, SaveBrandRequest request, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    Task<IReadOnlyList<ConditionItem>> ListConditionsAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<bool> SaveConditionAsync(string code, SaveConditionRequest request, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    Task<IReadOnlyList<ModelItem>> ListModelsAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<bool> SaveModelAsync(string code, SaveModelRequest request, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    Task<IReadOnlyList<LabelTemplateItem>> ListLabelTemplatesAsync(string? sourceType, string? formCode, bool includeInactive, CancellationToken cancellationToken);

    Task<bool> SaveLabelTemplateAsync(string code, SaveLabelTemplateRequest request, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    Task<IReadOnlyList<TaxGroupItem>> ListTaxGroupsAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<bool> SaveTaxGroupAsync(string code, SaveTaxGroupRequest request, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    Task<IReadOnlyList<TaxRateItem>> ListTaxRatesAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<bool> SaveTaxRateAsync(string code, SaveTaxRateRequest request, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    Task<bool> SaveOrganizationAsync(string code, string name, bool isActive, string? extraJson, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    Task<PagedList<TreeNode>> ChildrenAsync(TreeMaster master, string? parentCode, bool includeInactive, int page, int pageSize, CancellationToken cancellationToken);

    Task<IReadOnlyList<TreeNode>> SearchAsync(TreeMaster master, string search, bool includeInactive, int top, CancellationToken cancellationToken);

    Task<TreeNodeDetails> GetAsync(TreeMaster master, string code, CancellationToken cancellationToken);

    Task<bool> SaveAsync(TreeMaster master, string code, TreeNodeChanges changes, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    Task<ImportResult> ImportAsync(TreeMaster master, IReadOnlyList<ImportRow> rows, bool validateOnly, CancellationToken cancellationToken);

    Task<IReadOnlyList<MasterFormLink>> ListMasterFormsAsync(CancellationToken cancellationToken);

    Task SaveMasterFormAsync(string masterType, string? formCode, CancellationToken cancellationToken);
}

/// <summary>Platform-operator calls. Only the SYSTEM organisation may use them; the procedures check it too.</summary>
public interface ITenantAdminRepository
{
    Task<IReadOnlyList<TenantSummary>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Counts for one tenant, read on a connection bound to that tenant.</summary>
    Task<TenantUsage> GetUsageAsync(int tenantId, CancellationToken cancellationToken);

    Task<int> CreateAsync(string code, string name, CancellationToken cancellationToken);

    Task ProvisionAsync(int tenantId, string adminUserName, string adminDisplayName, string? adminEmail, string passwordHash, CancellationToken cancellationToken);

    Task SetStatusAsync(string code, byte status, CancellationToken cancellationToken);
}

public interface ITenantSettingRepository
{
    Task<TenantSettings> GetAsync(CancellationToken cancellationToken);

    Task SaveAsync(TenantSettingsValues values, byte[]? expectedRowVersion, CancellationToken cancellationToken);
}

public interface IRefreshTokenRepository
{
    Task CreateAsync(long userId, byte[] tokenHash, Guid familyId, DateTime expiresAt, string? clientIp, string? userAgent, CancellationToken cancellationToken);

    Task<RefreshRotation> RotateAsync(byte[] tokenHash, byte[] newTokenHash, DateTime newExpiresAt, string? clientIp, CancellationToken cancellationToken);

    Task RevokeFamilyAsync(byte[] tokenHash, string reason, CancellationToken cancellationToken);
}

public interface ITokenService
{
    /// <summary>Creates an access token for one sign-in session (refresh-token family).</summary>
    AccessToken CreateAccessToken(UserProfile user, Guid sessionId);

    /// <summary>Creates a refresh token bound to a tenant. Only the hash is stored.</summary>
    IssuedRefreshToken CreateRefreshToken(int tenantId);

    /// <summary>Reads the tenant from a refresh token and hashes it, or returns null for a malformed token.</summary>
    ParsedRefreshToken? ParseRefreshToken(string token);
}

public interface IPasswordService
{
    PasswordCheck Verify(string hash, string password);

    string Hash(string password);
}

public interface ISecurityEventLogger
{
    Task LogAsync(SecurityEvent securityEvent, CancellationToken cancellationToken);
}

public interface ILogQueryRepository
{
    Task<RequestTrace> GetTraceAsync(string correlationId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ApiLogRow>> ListApiLogsAsync(ApiLogFilter filter, DateTime fromUtc, DateTime toUtc, long? beforeId, int take, CancellationToken cancellationToken);

    Task<IReadOnlyList<DbLogRow>> ListDbLogsAsync(DbLogFilter filter, DateTime fromUtc, DateTime toUtc, long? beforeId, int take, CancellationToken cancellationToken);

    Task<IReadOnlyList<SecurityEventRow>> ListSecurityEventsAsync(SecurityEventFilter filter, DateTime fromUtc, DateTime toUtc, long? beforeId, int take, CancellationToken cancellationToken);

    Task<IReadOnlyList<AuditRow>> ListAuditAsync(AuditFilter filter, DateTime fromUtc, DateTime toUtc, long? beforeId, int take, CancellationToken cancellationToken);

    Task<IReadOnlyList<AuditRow>> EntityHistoryAsync(string module, string entityType, string entityId, long? beforeId, int take, CancellationToken cancellationToken);

    Task<RetentionStatus> GetRetentionStatusAsync(CancellationToken cancellationToken);
}

/// <summary>Runs the nightly log clean-up. Every call is bound to one tenant's connection, except the unassigned ones.</summary>
public interface IRetentionRepository
{
    Task<IReadOnlyList<RetentionTenant>> ListTenantsAsync(CancellationToken cancellationToken);

    Task<RetentionSettings> GetSettingsAsync(int tenantId, CancellationToken cancellationToken);

    Task<int> PurgeBatchAsync(int tenantId, string kind, DateOnly runDate, int batchSize, CancellationToken cancellationToken);

    Task FinishAsync(int tenantId, DateOnly runDate, bool succeeded, string? errorMessage, CancellationToken cancellationToken);

    Task<int> PurgeUnassignedBatchAsync(string kind, int batchSize, CancellationToken cancellationToken);
}

public sealed record LoginAttemptOutcome(int AccessFailedCount, DateTime? LockoutEndUtc);

public enum RefreshRotationStatus
{
    Ok,
    Invalid,
    Expired,
    Reused,
    UserInactive,
}

public sealed record RefreshRotation(RefreshRotationStatus Status, long? UserId, Guid? FamilyId = null);

public sealed record AccessToken(string Token, DateTime ExpiresAt);

public sealed record IssuedRefreshToken(string Token, byte[] Hash, DateTime ExpiresAt);

public sealed record ParsedRefreshToken(int TenantId, byte[] Hash);

public enum PasswordCheck
{
    Failed,
    Success,
    SuccessRehashNeeded,
}

public sealed record SecurityEvent(string EventType, bool IsSuccess, int? TenantId, long? UserId, string? UserName, string? Detail);

public static class SecurityEventTypes
{
    public const string LoginSucceeded = "LoginSucceeded";
    public const string LoginFailed = "LoginFailed";
    public const string LockedOut = "LockedOut";
    public const string TokenRefreshed = "TokenRefreshed";
    public const string TokenRefreshFailed = "TokenRefreshFailed";
    public const string TokenReuseDetected = "TokenReuseDetected";
    public const string Logout = "Logout";
    public const string TempPasswordExpired = "TempPasswordExpired";
    public const string PasswordChanged = "PasswordChanged";
    public const string PasswordChangeFailed = "PasswordChangeFailed";
    public const string PasswordReset = "PasswordReset";
    public const string AccountUnlocked = "AccountUnlocked";
    public const string AccountDeactivated = "AccountDeactivated";
    public const string RolesChanged = "RolesChanged";
    public const string RoleSaved = "RoleSaved";
    public const string RoleDeleted = "RoleDeleted";
    public const string SessionRevoked = "SessionRevoked";
    public const string TenantCreated = "TenantCreated";
    public const string TenantSuspended = "TenantSuspended";
    public const string TenantReactivated = "TenantReactivated";
    public const string LogsExported = "LogsExported";
}
