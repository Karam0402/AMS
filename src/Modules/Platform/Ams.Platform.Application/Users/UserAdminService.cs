using Ams.Platform.Application.Abstractions;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Results;
using Ams.SharedKernel.Security;

namespace Ams.Platform.Application.Users;

public interface IUserAdminService
{
    Task<Result<PagedList<UserListItem>>> ListAsync(UserListFilter filter, int page, int pageSize, CancellationToken cancellationToken);

    Task<Result<UserDetails>> GetAsync(Guid userId, CancellationToken cancellationToken);

    Task<Result<UserCreated>> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken);

    Task<Result<UserDetails>> UpdateAsync(Guid userId, UpdateUserRequest request, CancellationToken cancellationToken);

    Task<Result<UserDetails>> SetRolesAsync(Guid userId, SetUserRolesRequest request, CancellationToken cancellationToken);

    Task<Result> ResetPasswordAsync(Guid userId, ResetPasswordRequest request, CancellationToken cancellationToken);

    Task<Result> UnlockAsync(Guid userId, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<SessionInfo>>> ListSessionsAsync(Guid userId, CancellationToken cancellationToken);

    Task<Result<SessionsRevoked>> RevokeSessionsAsync(Guid userId, Guid? sessionId, CancellationToken cancellationToken);
}

/// <summary>
/// User administration. The stored procedures enforce the guards that need data (own account, role escalation,
/// last administrator, concurrent edits); this service checks the input, applies the password policy, logs
/// security events and refreshes cached permissions.
/// </summary>
public sealed class UserAdminService(
    IUserRepository users,
    ITenantSettingRepository settings,
    IPasswordService passwords,
    IPermissionCache permissionCache,
    ISecurityEventLogger securityLog,
    IRequestContext requestContext) : IUserAdminService
{
    private static readonly string[] Statuses = ["active", "inactive", "locked"];

    public async Task<Result<PagedList<UserListItem>>> ListAsync(UserListFilter filter, int page, int pageSize, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        if (filter.Search?.Length > 100)
        {
            return Error.Validation("SEARCH_TOO_LONG", "Search text can be at most 100 characters.", "search");
        }

        var status = string.IsNullOrWhiteSpace(filter.Status) ? null : filter.Status.Trim().ToLowerInvariant();
        if (status is not null && !Statuses.Contains(status))
        {
            return Error.Validation("INVALID_STATUS", "Status must be active, inactive or locked.", "status");
        }

        if (filter.RoleCode?.Length > 50 || filter.DepartmentCode?.Length > 50)
        {
            return Error.Validation("INVALID_FILTER", "Role and department codes can be at most 50 characters.");
        }

        var clean = filter with
        {
            Search = NullIfEmpty(filter.Search),
            RoleCode = NullIfEmpty(filter.RoleCode)?.ToUpperInvariant(),
            Status = status,
            DepartmentCode = NullIfEmpty(filter.DepartmentCode),
        };
        return await users.ListAsync(clean, Math.Max(page, 1), Math.Clamp(pageSize, 1, 200), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<UserDetails>> GetAsync(Guid userId, CancellationToken cancellationToken) =>
        await users.GetAsync(userId, cancellationToken).ConfigureAwait(false);

    public async Task<Result<UserCreated>> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var policy = await settings.GetAsync(cancellationToken).ConfigureAwait(false);
        var weak = PasswordRules.Check(request.TemporaryPassword, request.UserName, policy.Values.PasswordMinLength, "temporaryPassword");
        if (weak.Count > 0)
        {
            return Result<UserCreated>.Failure(weak);
        }

        var user = new NewUser(
            request.UserName.Trim(),
            request.DisplayName.Trim(),
            NullIfEmpty(request.Email),
            NullIfEmpty(request.Phone),
            NullIfEmpty(request.DepartmentCode),
            NullIfEmpty(request.LocationCode),
            NormalizeRoles(request.Roles),
            Preferences(request.ReportingManagerUserName, request.LanguageCode, request.CurrencyCode, request.TimeZone, request.DefaultScreen));
        var id = await users.CreateAsync(user, passwords.Hash(request.TemporaryPassword), cancellationToken).ConfigureAwait(false);
        permissionCache.InvalidateTenant(TenantId);
        return new UserCreated(id);
    }

    public async Task<Result<UserDetails>> UpdateAsync(Guid userId, UpdateUserRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        byte[]? expected = null;
        if (request.RowVersion is not null)
        {
            if (!RowVersion.TryDecode(request.RowVersion, out var decoded))
            {
                return Error.Validation("INVALID_ROW_VERSION", "The row version is not valid. Reload and try again.", "rowVersion");
            }

            expected = decoded;
        }

        var changes = new UserChanges(
            request.DisplayName.Trim(),
            NullIfEmpty(request.Email),
            NullIfEmpty(request.Phone),
            NullIfEmpty(request.DepartmentCode),
            NullIfEmpty(request.LocationCode),
            request.IsActive,
            Preferences(request.ReportingManagerUserName, request.LanguageCode, request.CurrencyCode, request.TimeZone, request.DefaultScreen));
        var deactivated = await users.UpdateAsync(userId, changes, expected, cancellationToken).ConfigureAwait(false);
        if (deactivated)
        {
            permissionCache.InvalidateTenant(TenantId);
            await LogAsync(SecurityEventTypes.AccountDeactivated, userId, null, cancellationToken).ConfigureAwait(false);
        }

        return await users.GetAsync(userId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<UserDetails>> SetRolesAsync(Guid userId, SetUserRolesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var roles = NormalizeRoles(request.Roles);
        await users.SetRolesAsync(userId, roles, cancellationToken).ConfigureAwait(false);
        permissionCache.InvalidateTenant(TenantId);
        await LogAsync(SecurityEventTypes.RolesChanged, userId, string.Join(',', roles), cancellationToken).ConfigureAwait(false);
        return await users.GetAsync(userId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result> ResetPasswordAsync(Guid userId, ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var target = await users.GetAsync(userId, cancellationToken).ConfigureAwait(false);
        var policy = await settings.GetAsync(cancellationToken).ConfigureAwait(false);
        var weak = PasswordRules.Check(request.TemporaryPassword, target.UserName, policy.Values.PasswordMinLength, "temporaryPassword");
        if (weak.Count > 0)
        {
            return Result.Failure(weak);
        }

        await users.ResetPasswordAsync(userId, passwords.Hash(request.TemporaryPassword), cancellationToken).ConfigureAwait(false);
        await LogAsync(SecurityEventTypes.PasswordReset, userId, null, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    public async Task<Result> UnlockAsync(Guid userId, CancellationToken cancellationToken)
    {
        await users.UnlockAsync(userId, cancellationToken).ConfigureAwait(false);
        await LogAsync(SecurityEventTypes.AccountUnlocked, userId, null, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<SessionInfo>>> ListSessionsAsync(Guid userId, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<SessionInfo>>.Success(await users.ListSessionsAsync(userId, cancellationToken).ConfigureAwait(false));

    public async Task<Result<SessionsRevoked>> RevokeSessionsAsync(Guid userId, Guid? sessionId, CancellationToken cancellationToken)
    {
        var revoked = await users.RevokeSessionsAsync(userId, sessionId, cancellationToken).ConfigureAwait(false);
        if (revoked > 0)
        {
            await LogAsync(SecurityEventTypes.SessionRevoked, userId, sessionId?.ToString() ?? "all", cancellationToken).ConfigureAwait(false);
        }

        return new SessionsRevoked(revoked);
    }

    internal static IReadOnlyList<string> NormalizeRoles(IReadOnlyList<string> roles) =>
        roles.Select(r => r.Trim().ToUpperInvariant()).Distinct(StringComparer.Ordinal).ToList();

    private static UserPreferences Preferences(string? manager, string? language, string? currency, string? timeZone, string? screen) =>
        new(NullIfEmpty(manager), NullIfEmpty(language), NullIfEmpty(currency)?.ToUpperInvariant(), NullIfEmpty(timeZone), NullIfEmpty(screen));

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private int TenantId => requestContext.TenantId ?? throw new InvalidOperationException("No tenant in the request context.");

    private Task LogAsync(string type, Guid target, string? detail, CancellationToken cancellationToken) =>
        securityLog.LogAsync(
            new SecurityEvent(type, true, requestContext.TenantId, requestContext.UserId, requestContext.UserName,
                detail is null ? $"Target user {target}" : $"Target user {target}: {detail}"),
            cancellationToken);
}
