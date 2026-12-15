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

    Task<PagedList<UserListItem>> ListAsync(string? search, int page, int pageSize, CancellationToken cancellationToken);
}

public interface IRefreshTokenRepository
{
    Task CreateAsync(long userId, byte[] tokenHash, Guid familyId, DateTime expiresAt, string? clientIp, CancellationToken cancellationToken);

    Task<RefreshRotation> RotateAsync(byte[] tokenHash, byte[] newTokenHash, DateTime newExpiresAt, string? clientIp, CancellationToken cancellationToken);

    Task RevokeFamilyAsync(byte[] tokenHash, string reason, CancellationToken cancellationToken);
}

public interface ITokenService
{
    AccessToken CreateAccessToken(UserProfile user);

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

public sealed record RefreshRotation(RefreshRotationStatus Status, long? UserId);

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
}
