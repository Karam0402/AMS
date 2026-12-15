using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Ams.Platform.Application.Abstractions;
using Ams.SharedKernel.Security;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Ams.Platform.Infrastructure.Security;

/// <summary>
/// Issues short-lived JWT access tokens and opaque refresh tokens.
/// Refresh token format: "{tenantId}.{43 random base64url chars}"; the tenant prefix lets the API open a tenant-scoped
/// connection before looking the token up. Only the SHA-256 hash is stored.
/// </summary>
internal sealed class TokenService(IOptions<JwtOptions> options, TimeProvider clock) : ITokenService
{
    public AccessToken CreateAccessToken(UserProfile user, Guid sessionId)
    {
        ArgumentNullException.ThrowIfNull(user);
        var settings = options.Value;
        var now = clock.GetUtcNow().UtcDateTime;
        var expires = now.AddMinutes(settings.AccessTokenMinutes);
        var claims = new List<Claim>
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.PublicId.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new Claim(AmsClaimTypes.UserId, user.UserId.ToString(CultureInfo.InvariantCulture)),
            new Claim(AmsClaimTypes.TenantId, user.TenantId.ToString(CultureInfo.InvariantCulture)),
            new Claim(AmsClaimTypes.TenantCode, user.TenantCode),
            new Claim(AmsClaimTypes.UserName, user.UserName),
            new Claim(AmsClaimTypes.SessionId, sessionId.ToString("D")),
        };
        if (user.MustChangePassword)
        {
            claims.Add(new Claim(AmsClaimTypes.PasswordChangeRequired, "1"));
        }

        var credentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SigningKey)), SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(settings.Issuer, settings.Audience, claims, now, expires, credentials);
        return new AccessToken(new JwtSecurityTokenHandler().WriteToken(token), expires);
    }

    public IssuedRefreshToken CreateRefreshToken(int tenantId)
    {
        var secret = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var token = string.Create(CultureInfo.InvariantCulture, $"{tenantId}.{secret}");
        return new IssuedRefreshToken(token, Hash(token), clock.GetUtcNow().UtcDateTime.AddDays(options.Value.RefreshTokenDays));
    }

    public ParsedRefreshToken? ParseRefreshToken(string token)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 200)
        {
            return null;
        }

        var dot = token.IndexOf('.', StringComparison.Ordinal);
        if (dot <= 0 || dot == token.Length - 1
            || !int.TryParse(token.AsSpan(0, dot), NumberStyles.None, CultureInfo.InvariantCulture, out var tenantId)
            || tenantId <= 0)
        {
            return null;
        }

        return new ParsedRefreshToken(tenantId, Hash(token));
    }

    private static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));
}
