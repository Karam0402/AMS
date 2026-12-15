using Ams.Platform.Application.Abstractions;
using Ams.Platform.Application.Users;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Results;

namespace Ams.Platform.Application.Account;

public interface IAccountService
{
    /// <summary>Changes the caller's password. Other sessions end; <paramref name="currentSessionId"/> stays signed in.</summary>
    Task<Result> ChangePasswordAsync(ChangePasswordRequest request, Guid? currentSessionId, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<SessionInfo>>> ListSessionsAsync(Guid? currentSessionId, CancellationToken cancellationToken);

    Task<Result> RevokeSessionAsync(Guid sessionId, CancellationToken cancellationToken);
}

/// <summary>What signed-in users do for themselves: change their password and manage their sessions.</summary>
public sealed class AccountService(
    IUserRepository users,
    IPasswordService passwords,
    ISecurityEventLogger securityLog,
    IRequestContext requestContext) : IAccountService
{
    public static readonly Error WrongCurrentPassword = Error.Validation("WRONG_PASSWORD", "The current password is incorrect.", "currentPassword");
    public static readonly Error PasswordReused = Error.Validation("PASSWORD_REUSED", "Choose a password you have not used recently.", "newPassword");

    public async Task<Result> ChangePasswordAsync(ChangePasswordRequest request, Guid? currentSessionId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (requestContext.UserId is not long userId)
        {
            return Result.Failure(Error.Unauthorized("UNAUTHENTICATED", "Sign in to continue."));
        }

        var state = await users.GetPasswordStateAsync(userId, cancellationToken).ConfigureAwait(false);
        if (state?.PasswordHash is null)
        {
            return Result.Failure(Error.NotFound("USER_NOT_FOUND", "User not found."));
        }

        if (passwords.Verify(state.PasswordHash, request.CurrentPassword) == PasswordCheck.Failed)
        {
            await LogAsync(SecurityEventTypes.PasswordChangeFailed, false, "Wrong current password", cancellationToken).ConfigureAwait(false);
            return Result.Failure(WrongCurrentPassword);
        }

        var weak = PasswordRules.Check(request.NewPassword, state.UserName, state.PasswordMinLength, "newPassword");
        if (weak.Count > 0)
        {
            return Result.Failure(weak);
        }

        // The current password counts as used, as do the last N kept in history.
        if (state.RecentHashes.Prepend(state.PasswordHash).Any(h => passwords.Verify(h, request.NewPassword) != PasswordCheck.Failed))
        {
            return Result.Failure(PasswordReused);
        }

        await users.ChangePasswordAsync(passwords.Hash(request.NewPassword), currentSessionId, cancellationToken).ConfigureAwait(false);
        await LogAsync(SecurityEventTypes.PasswordChanged, true, null, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<SessionInfo>>> ListSessionsAsync(Guid? currentSessionId, CancellationToken cancellationToken)
    {
        var sessions = await users.ListSessionsAsync(null, cancellationToken).ConfigureAwait(false);
        foreach (var session in sessions)
        {
            session.IsCurrent = session.SessionId == currentSessionId;
        }

        return Result<IReadOnlyList<SessionInfo>>.Success(sessions);
    }

    public async Task<Result> RevokeSessionAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var revoked = await users.RevokeSessionsAsync(null, sessionId, cancellationToken).ConfigureAwait(false);
        if (revoked == 0)
        {
            return Result.Failure(Error.NotFound("SESSION_NOT_FOUND", "The session was not found or has already ended."));
        }

        await LogAsync(SecurityEventTypes.SessionRevoked, true, $"Own session {sessionId}", cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    private Task LogAsync(string type, bool success, string? detail, CancellationToken cancellationToken) =>
        securityLog.LogAsync(new SecurityEvent(type, success, requestContext.TenantId, requestContext.UserId, requestContext.UserName, detail), cancellationToken);
}
