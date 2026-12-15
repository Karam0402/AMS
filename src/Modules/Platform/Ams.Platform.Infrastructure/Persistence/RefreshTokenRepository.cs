using Ams.Infrastructure.Data.Sql;
using Ams.Platform.Application.Abstractions;

namespace Ams.Platform.Infrastructure.Persistence;

internal sealed class RefreshTokenRepository(IStoredProcedureExecutor sp) : IRefreshTokenRepository
{
    public Task CreateAsync(long userId, byte[] tokenHash, Guid familyId, DateTime expiresAt, string? clientIp, string? userAgent, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(
            new SpCommand("Security.usp_RefreshToken_Create", new { TargetUserId = userId, TokenHash = tokenHash, FamilyId = familyId, ExpiresAt = expiresAt, ClientIp = clientIp, UserAgent = userAgent }),
            cancellationToken);

    public async Task<RefreshRotation> RotateAsync(byte[] tokenHash, byte[] newTokenHash, DateTime newExpiresAt, string? clientIp, CancellationToken cancellationToken)
    {
        var row = await sp.QuerySingleOrDefaultAsync<RotationRow>(
            new SpCommand("Security.usp_RefreshToken_Rotate", new { TokenHash = tokenHash, NewTokenHash = newTokenHash, NewExpiresAt = newExpiresAt, ClientIp = clientIp }),
            cancellationToken).ConfigureAwait(false);

        var status = row?.Status switch
        {
            "OK" => RefreshRotationStatus.Ok,
            "EXPIRED" => RefreshRotationStatus.Expired,
            "REUSED" => RefreshRotationStatus.Reused,
            "USER_INACTIVE" => RefreshRotationStatus.UserInactive,
            _ => RefreshRotationStatus.Invalid,
        };
        return new RefreshRotation(status, row?.UserId, row?.FamilyId);
    }

    public Task RevokeFamilyAsync(byte[] tokenHash, string reason, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(new SpCommand("Security.usp_RefreshToken_RevokeFamily", new { TokenHash = tokenHash, Reason = reason }), cancellationToken);

    private sealed class RotationRow
    {
        public string Status { get; init; } = string.Empty;

        public long? UserId { get; init; }

        public Guid? FamilyId { get; init; }
    }
}
