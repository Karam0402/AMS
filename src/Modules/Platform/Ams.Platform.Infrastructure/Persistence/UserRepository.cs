using Ams.Infrastructure.Data.Sql;
using Ams.Platform.Application.Abstractions;
using Ams.Platform.Domain.Users;
using System.Text.Json;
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
                    Phone = user.Phone,
                    IsActive = user.IsActive,
                    LastLoginAt = user.LastLoginAt,
                    MustChangePassword = user.MustChangePassword,
                    TenantId = user.TenantId,
                    TenantCode = user.TenantCode,
                    TenantName = user.TenantName,
                    LanguageCode = user.LanguageCode ?? "en",
                    CurrencyCode = user.CurrencyCode,
                    TimeZone = user.TimeZone,
                    DefaultScreen = user.DefaultScreen,
                    LocationCode = user.LocationCode,
                    Roles = roles,
                };
            },
            cancellationToken);

    public async Task<IReadOnlySet<string>> GetPermissionsAsync(long userId, CancellationToken cancellationToken)
    {
        var codes = await sp.QueryAsync<string>(new SpCommand("Security.usp_User_GetPermissions", new { TargetUserId = userId }), cancellationToken).ConfigureAwait(false);
        return codes.ToHashSet(StringComparer.Ordinal);
    }

    public Task<PagedList<UserListItem>> ListAsync(UserListFilter filter, int page, int pageSize, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Security.usp_User_List", new
            {
                filter.Search,
                filter.RoleCode,
                filter.Status,
                filter.DepartmentCode,
                PageNumber = page,
                PageSize = pageSize,
            }),
            async grid =>
            {
                var items = (await grid.ReadAsync<UserListItem>().ConfigureAwait(false)).ToList();
                var total = await grid.ReadSingleAsync<long>().ConfigureAwait(false);
                return new PagedList<UserListItem>(items, page, pageSize, total);
            },
            cancellationToken);

    public Task<UserDetails> GetAsync(Guid publicId, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Security.usp_User_Get", new { TargetPublicId = publicId }),
            async grid =>
            {
                var row = await grid.ReadSingleAsync<UserDetailsRow>().ConfigureAwait(false);
                var roles = (await grid.ReadAsync<RoleRef>().ConfigureAwait(false)).ToList();
                return new UserDetails
                {
                    PublicId = row.PublicId,
                    UserName = row.UserName,
                    DisplayName = row.DisplayName,
                    Email = row.Email,
                    Phone = row.Phone,
                    IsActive = row.IsActive,
                    LastLoginAt = row.LastLoginAt,
                    IsLockedOut = row.IsLockedOut,
                    LockoutEndUtc = row.LockoutEndUtc,
                    MustChangePassword = row.MustChangePassword,
                    PasswordChangedAt = row.PasswordChangedAt,
                    CreatedAt = row.CreatedAt,
                    ModifiedAt = row.ModifiedAt,
                    DepartmentCode = row.DepartmentCode,
                    DepartmentName = row.DepartmentName,
                    LocationCode = row.LocationCode,
                    LocationName = row.LocationName,
                    ReportingManagerUserName = row.ReportingManagerUserName,
                    ReportingManagerName = row.ReportingManagerName,
                    ReportingManagerEmail = row.ReportingManagerEmail,
                    LanguageCode = row.LanguageCode,
                    CurrencyCode = row.CurrencyCode,
                    TimeZone = row.TimeZone,
                    DefaultScreen = row.DefaultScreen,
                    OrganizationLanguageCode = row.OrganizationLanguageCode ?? "en",
                    OrganizationCurrencyCode = row.OrganizationCurrencyCode,
                    OrganizationTimeZone = row.OrganizationTimeZone,
                    RowVersion = RowVersion.Encode(row.RowVer),
                    Roles = roles,
                };
            },
            cancellationToken);

    public async Task<Guid> CreateAsync(NewUser user, string passwordHash, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        return await sp.QuerySingleOrDefaultAsync<Guid>(
            new SpCommand("Security.usp_User_Create", new
            {
                user.UserName,
                user.DisplayName,
                user.Email,
                user.Phone,
                user.DepartmentCode,
                user.LocationCode,
                user.Preferences.ReportingManagerUserName,
                user.Preferences.LanguageCode,
                user.Preferences.CurrencyCode,
                user.Preferences.TimeZone,
                user.Preferences.DefaultScreen,
                PasswordHash = passwordHash,
                RoleCodesJson = JsonSerializer.Serialize(user.RoleCodes),
            }),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> UpdateAsync(Guid publicId, UserChanges changes, byte[]? expectedRowVersion, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(changes);
        return await sp.QuerySingleOrDefaultAsync<bool>(
            new SpCommand("Security.usp_User_Update", new
            {
                TargetPublicId = publicId,
                changes.DisplayName,
                changes.Email,
                changes.Phone,
                changes.DepartmentCode,
                changes.LocationCode,
                changes.Preferences.ReportingManagerUserName,
                changes.Preferences.LanguageCode,
                changes.Preferences.CurrencyCode,
                changes.Preferences.TimeZone,
                changes.Preferences.DefaultScreen,
                changes.IsActive,
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken).ConfigureAwait(false);
    }

    public Task SetRolesAsync(Guid publicId, IReadOnlyList<string> roleCodes, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(new SpCommand("Security.usp_User_SetRoles", new { TargetPublicId = publicId, RoleCodesJson = JsonSerializer.Serialize(roleCodes) }), cancellationToken);

    public Task ResetPasswordAsync(Guid publicId, string passwordHash, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(new SpCommand("Security.usp_User_ResetPassword", new { TargetPublicId = publicId, PasswordHash = passwordHash }), cancellationToken);

    public Task UnlockAsync(Guid publicId, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(new SpCommand("Security.usp_User_Unlock", new { TargetPublicId = publicId }), cancellationToken);

    public Task<PasswordState?> GetPasswordStateAsync(long userId, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Security.usp_User_GetPasswordState", new { TargetUserId = userId }),
            async grid =>
            {
                var row = await grid.ReadSingleOrDefaultAsync<PasswordStateRow>().ConfigureAwait(false);
                var history = (await grid.ReadAsync<string>().ConfigureAwait(false)).ToList();
                return row is null ? null : new PasswordState
                {
                    UserName = row.UserName,
                    PasswordHash = row.PasswordHash,
                    MustChangePassword = row.MustChangePassword,
                    PasswordMinLength = row.PasswordMinLength,
                    RecentHashes = history,
                };
            },
            cancellationToken);

    public Task ChangePasswordAsync(string newPasswordHash, Guid? keepSessionId, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(new SpCommand("Security.usp_User_ChangePassword", new { NewPasswordHash = newPasswordHash, KeepFamilyId = keepSessionId }), cancellationToken);

    public Task<IReadOnlyList<SessionInfo>> ListSessionsAsync(Guid? publicId, CancellationToken cancellationToken) =>
        sp.QueryAsync<SessionInfo>(new SpCommand("Security.usp_Session_List", new { TargetPublicId = publicId }), cancellationToken);

    public async Task<int> RevokeSessionsAsync(Guid? publicId, Guid? sessionId, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<int>(new SpCommand("Security.usp_Session_Revoke", new { TargetPublicId = publicId, SessionId = sessionId }), cancellationToken).ConfigureAwait(false);

    private sealed class LoginAttemptRow
    {
        public int AccessFailedCount { get; init; }

        public DateTime? LockoutEndUtc { get; init; }
    }

    private sealed class PasswordStateRow
    {
        public string UserName { get; init; } = string.Empty;
        public string? PasswordHash { get; init; }
        public bool MustChangePassword { get; init; }
        public int PasswordMinLength { get; init; }
    }

    private sealed class UserDetailsRow
    {
        public Guid PublicId { get; init; }
        public string UserName { get; init; } = string.Empty;
        public string DisplayName { get; init; } = string.Empty;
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
        public string? LanguageCode { get; init; }
        public string? CurrencyCode { get; init; }
        public string? TimeZone { get; init; }
        public string? DefaultScreen { get; init; }
        public string? OrganizationLanguageCode { get; init; }
        public string? OrganizationCurrencyCode { get; init; }
        public string? OrganizationTimeZone { get; init; }
        public byte[] RowVer { get; init; } = [];
    }

    private sealed class UserProfileRow
    {
        public long UserId { get; init; }
        public Guid PublicId { get; init; }
        public string UserName { get; init; } = string.Empty;
        public string DisplayName { get; init; } = string.Empty;
        public string? Email { get; init; }
        public string? Phone { get; init; }
        public bool IsActive { get; init; }
        public DateTime? LastLoginAt { get; init; }
        public bool MustChangePassword { get; init; }
        public int TenantId { get; init; }
        public string TenantCode { get; init; } = string.Empty;
        public string TenantName { get; init; } = string.Empty;
        public string? LanguageCode { get; init; }
        public string? CurrencyCode { get; init; }
        public string? TimeZone { get; init; }
        public string? DefaultScreen { get; init; }
        public string? LocationCode { get; init; }
    }
}
