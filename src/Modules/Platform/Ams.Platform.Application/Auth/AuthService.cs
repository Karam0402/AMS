using Ams.Platform.Application.Abstractions;
using Ams.Platform.Domain.Users;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Results;
using Microsoft.Extensions.Options;

namespace Ams.Platform.Application.Auth;

public interface IAuthService
{
    Task<Result<AuthTokensResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken);

    Task<Result<AuthTokensResponse>> RefreshAsync(RefreshRequest request, CancellationToken cancellationToken);

    Task<Result> LogoutAsync(RefreshRequest request, CancellationToken cancellationToken);
}

/// <summary>Sign-in, token refresh with rotation and reuse detection, and sign-out.</summary>
public sealed class AuthService(
    ITenantRepository tenants,
    IUserRepository users,
    IRefreshTokenRepository refreshTokens,
    ITokenService tokens,
    IPasswordService passwords,
    ISecurityEventLogger securityLog,
    IRequestContext requestContext,
    IRequestContextSetter requestContextSetter,
    IOptions<AuthOptions> options,
    TimeProvider clock) : IAuthService
{
    // One message for unknown tenant, unknown user and wrong password, so callers cannot discover accounts.
    public static readonly Error InvalidCredentials = Error.Unauthorized("INVALID_CREDENTIALS", "The organisation code, user name or password is incorrect.");
    public static readonly Error AccountLocked = Error.Unauthorized("ACCOUNT_LOCKED", "The account is temporarily locked after too many failed attempts. Try again later.");
    public static readonly Error InvalidRefreshToken = Error.Unauthorized("INVALID_REFRESH_TOKEN", "The session has expired. Sign in again.");
    public static readonly Error TempPasswordExpired = Error.Unauthorized("TEMP_PASSWORD_EXPIRED", "Your temporary password has expired. Ask an administrator to reset it.");

    public async Task<Result<AuthTokensResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenant = await tenants.GetByCodeAsync(request.TenantCode.Trim(), cancellationToken).ConfigureAwait(false);
        if (tenant is null || !tenant.CanSignIn)
        {
            await LogAsync(SecurityEventTypes.LoginFailed, false, tenant?.TenantId, null, request.UserName, tenant is null ? "Unknown tenant" : "Tenant not active", cancellationToken).ConfigureAwait(false);
            return InvalidCredentials;
        }

        // From here every database call is scoped to this tenant by Row-Level Security.
        requestContextSetter.SetCaller(tenant.TenantId, null, null);

        var user = await users.GetForLoginAsync(UserAccount.Normalize(request.UserName), cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            await LogAsync(SecurityEventTypes.LoginFailed, false, tenant.TenantId, null, request.UserName, "Unknown user", cancellationToken).ConfigureAwait(false);
            return InvalidCredentials;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var block = user.GetSignInBlock(now);
        if (block == SignInBlock.LockedOut)
        {
            await LogAsync(SecurityEventTypes.LoginFailed, false, tenant.TenantId, user.UserId, user.UserName, "Account locked", cancellationToken).ConfigureAwait(false);
            return AccountLocked;
        }

        if (block is not null)
        {
            await LogAsync(SecurityEventTypes.LoginFailed, false, tenant.TenantId, user.UserId, user.UserName, $"Sign-in blocked: {block}", cancellationToken).ConfigureAwait(false);
            return InvalidCredentials;
        }

        var check = passwords.Verify(user.PasswordHash!, request.Password);
        var maxFailed = user.MaxFailedAttempts ?? options.Value.MaxFailedAttempts;
        var lockoutMinutes = user.LockoutMinutes ?? options.Value.LockoutMinutes;
        if (check == PasswordCheck.Failed)
        {
            var outcome = await users.RecordLoginResultAsync(user.UserId, false, maxFailed, lockoutMinutes, null, cancellationToken).ConfigureAwait(false);
            var lockedNow = outcome.LockoutEndUtc > now;
            await LogAsync(lockedNow ? SecurityEventTypes.LockedOut : SecurityEventTypes.LoginFailed, false, tenant.TenantId, user.UserId, user.UserName, "Wrong password", cancellationToken).ConfigureAwait(false);
            return lockedNow ? AccountLocked : InvalidCredentials;
        }

        // Checked only after the password is right, so the message reveals nothing to someone guessing.
        if (user.IsTemporaryPasswordExpired(now))
        {
            await LogAsync(SecurityEventTypes.TempPasswordExpired, false, tenant.TenantId, user.UserId, user.UserName, null, cancellationToken).ConfigureAwait(false);
            return TempPasswordExpired;
        }

        var rehash = check == PasswordCheck.SuccessRehashNeeded ? passwords.Hash(request.Password) : null;
        await users.RecordLoginResultAsync(user.UserId, true, maxFailed, lockoutMinutes, rehash, cancellationToken).ConfigureAwait(false);
        requestContextSetter.SetCaller(tenant.TenantId, user.UserId, user.UserName);

        var profile = await users.GetProfileAsync(user.UserId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Signed-in user profile not found.");
        var response = await IssueTokensAsync(profile, familyId: Guid.NewGuid(), cancellationToken).ConfigureAwait(false);
        await LogAsync(SecurityEventTypes.LoginSucceeded, true, tenant.TenantId, user.UserId, user.UserName, null, cancellationToken).ConfigureAwait(false);
        return response;
    }

    public async Task<Result<AuthTokensResponse>> RefreshAsync(RefreshRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var parsed = tokens.ParseRefreshToken(request.RefreshToken);
        if (parsed is null)
        {
            return InvalidRefreshToken;
        }

        requestContextSetter.SetCaller(parsed.TenantId, null, null);
        var next = tokens.CreateRefreshToken(parsed.TenantId);
        var rotation = await refreshTokens.RotateAsync(parsed.Hash, next.Hash, next.ExpiresAt, requestContext.ClientIp, cancellationToken).ConfigureAwait(false);
        if (rotation.Status != RefreshRotationStatus.Ok || rotation.UserId is not long userId)
        {
            var type = rotation.Status == RefreshRotationStatus.Reused ? SecurityEventTypes.TokenReuseDetected : SecurityEventTypes.TokenRefreshFailed;
            await LogAsync(type, false, parsed.TenantId, rotation.UserId, null, rotation.Status.ToString(), cancellationToken).ConfigureAwait(false);
            return InvalidRefreshToken;
        }

        requestContextSetter.SetCaller(parsed.TenantId, userId, null);
        var profile = await users.GetProfileAsync(userId, cancellationToken).ConfigureAwait(false);
        if (profile is null)
        {
            return InvalidRefreshToken;
        }

        var access = tokens.CreateAccessToken(profile, rotation.FamilyId ?? Guid.Empty);
        await LogAsync(SecurityEventTypes.TokenRefreshed, true, parsed.TenantId, userId, profile.UserName, null, cancellationToken).ConfigureAwait(false);
        return new AuthTokensResponse(access.Token, access.ExpiresAt, next.Token, next.ExpiresAt, ToUser(profile));
    }

    public async Task<Result> LogoutAsync(RefreshRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var parsed = tokens.ParseRefreshToken(request.RefreshToken);
        if (parsed is null)
        {
            return Result.Success();
        }

        if (requestContext.TenantId is int tenantId && tenantId != parsed.TenantId)
        {
            return Result.Failure(InvalidRefreshToken);
        }

        requestContextSetter.SetCaller(parsed.TenantId, requestContext.UserId, requestContext.UserName);
        await refreshTokens.RevokeFamilyAsync(parsed.Hash, "Logout", cancellationToken).ConfigureAwait(false);
        await LogAsync(SecurityEventTypes.Logout, true, parsed.TenantId, requestContext.UserId, requestContext.UserName, null, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    private async Task<AuthTokensResponse> IssueTokensAsync(UserProfile profile, Guid familyId, CancellationToken cancellationToken)
    {
        var access = tokens.CreateAccessToken(profile, familyId);
        var refresh = tokens.CreateRefreshToken(profile.TenantId);
        await refreshTokens.CreateAsync(profile.UserId, refresh.Hash, familyId, refresh.ExpiresAt, requestContext.ClientIp, requestContext.UserAgent, cancellationToken).ConfigureAwait(false);
        return new AuthTokensResponse(access.Token, access.ExpiresAt, refresh.Token, refresh.ExpiresAt, ToUser(profile));
    }

    private static AuthenticatedUser ToUser(UserProfile p) => new(p.PublicId, p.UserName, p.DisplayName, p.TenantCode, p.TenantName, p.MustChangePassword);

    private Task LogAsync(string type, bool success, int? tenantId, long? userId, string? userName, string? detail, CancellationToken cancellationToken) =>
        securityLog.LogAsync(new SecurityEvent(type, success, tenantId, userId, userName, detail), cancellationToken);
}
