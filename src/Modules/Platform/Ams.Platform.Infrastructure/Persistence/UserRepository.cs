using Ams.Infrastructure.Data.Sql;
using Ams.Platform.Application.Abstractions;
using Ams.Platform.Domain.Users;
using Ams.SharedKernel.Api;

namespace Ams.Platform.Infrastructure.Persistence;

internal sealed class UserRepository(IStoredProcedureExecutor sp) : IUserRepository
{
    public Task<UserAccount?> GetForLoginAsync(string normalizedUserName, CancellationToken cancellationToken) =>
        sp.QuerySingleOrDefaultAsync<UserAccount>(new SpCommand("Security.usp_User_GetForLogin", new { NormalizedUserName = normalizedUserName }), cancellationToken);

    public async Task<LoginAttemptOutcome> RecordLoginResultAsync(long userId, bool succeeded, int maxFailedAttempts, int lockoutMinutes, string? newPasswordHash, CancellationToken cancellationToken)
    {
        var row = await sp.QuerySingleOrDefaultAsync<LoginAttemptRow>(
            new SpCommand("Security.usp_User_RecordLoginResult", new
            {
                TargetUserId = userId,
                Succeeded = succeeded,
                MaxFailedAttempts = maxFailedAttempts,
                LockoutMinutes = lockoutMinutes,
                NewPasswordHash = newPasswordHash,
            }),
            cancellationToken).ConfigureAwait(false);
        return new LoginAttemptOutcome(row?.AccessFailedCount ?? 0, row?.LockoutEndUtc);
    }

    public Task<UserProfile?> GetProfileAsync(long userId, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Security.usp_User_GetProfile", new { TargetUserId = userId }),
            async grid =>
            {
                var user = await grid.ReadSingleOrDefaultAsync<UserProfileRow>().ConfigureAwait(false);
                var roles = (await grid.ReadAsync<RoleSummary>().ConfigureAwait(false)).ToList();
                return user is null ? null : new UserProfile
                {
                    UserId = user.UserId,
                    PublicId = user.PublicId,
                    UserName = user.UserName,
                    DisplayName = user.DisplayName,
                    Email = user.Email,
                    IsActive = user.IsActive,
                    LastLoginAt = user.LastLoginAt,
                    TenantId = user.TenantId,
                    TenantCode = user.TenantCode,
                    TenantName = user.TenantName,
                    Roles = roles,
                };
            },
            cancellationToken);

    public async Task<IReadOnlySet<string>> GetPermissionsAsync(long userId, CancellationToken cancellationToken)
    {
        var codes = await sp.QueryAsync<string>(new SpCommand("Security.usp_User_GetPermissions", new { TargetUserId = userId }), cancellationToken).ConfigureAwait(false);
        return codes.ToHashSet(StringComparer.Ordinal);
    }

    public Task<PagedList<UserListItem>> ListAsync(string? search, int page, int pageSize, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Security.usp_User_List", new { Search = search, PageNumber = page, PageSize = pageSize }),
            async grid =>
            {
                var items = (await grid.ReadAsync<UserListItem>().ConfigureAwait(false)).ToList();
                var total = await grid.ReadSingleAsync<long>().ConfigureAwait(false);
                return new PagedList<UserListItem>(items, page, pageSize, total);
            },
            cancellationToken);

    private sealed class LoginAttemptRow
    {
        public int AccessFailedCount { get; init; }

        public DateTime? LockoutEndUtc { get; init; }
    }

    private sealed class UserProfileRow
    {
        public long UserId { get; init; }
        public Guid PublicId { get; init; }
        public string UserName { get; init; } = string.Empty;
        public string DisplayName { get; init; } = string.Empty;
        public string? Email { get; init; }
        public bool IsActive { get; init; }
        public DateTime? LastLoginAt { get; init; }
        public int TenantId { get; init; }
        public string TenantCode { get; init; } = string.Empty;
        public string TenantName { get; init; } = string.Empty;
    }
}
