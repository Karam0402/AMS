using System.IdentityModel.Tokens.Jwt;
using Ams.Platform.Application.Abstractions;
using Ams.Platform.Infrastructure.Security;
using Ams.SharedKernel.Security;
using Microsoft.Extensions.Options;

namespace Ams.UnitTests.Platform;

public class TokenServiceTests
{
    private static readonly TokenService Service = new(
        Options.Create(new JwtOptions { SigningKey = "unit-test-signing-key-0123456789abcdef", AccessTokenMinutes = 15, RefreshTokenDays = 7 }),
        TimeProvider.System);

    [Fact]
    public void Access_token_carries_tenant_and_user_claims()
    {
        var profile = new UserProfile { UserId = 42, PublicId = Guid.NewGuid(), UserName = "admin", DisplayName = "Admin", TenantId = 3, TenantCode = "ACME", TenantName = "Acme" };

        var session = Guid.NewGuid();
        var token = new JwtSecurityTokenHandler().ReadJwtToken(Service.CreateAccessToken(profile, session).Token);

        Assert.Equal("42", token.Claims.Single(c => c.Type == AmsClaimTypes.UserId).Value);
        Assert.Equal("3", token.Claims.Single(c => c.Type == AmsClaimTypes.TenantId).Value);
        Assert.Equal(profile.PublicId.ToString(), token.Subject);
        Assert.True(token.ValidTo <= DateTime.UtcNow.AddMinutes(16));
        Assert.Equal(session.ToString("D"), token.Claims.Single(c => c.Type == AmsClaimTypes.SessionId).Value);
        Assert.DoesNotContain(token.Claims, c => c.Type == AmsClaimTypes.PasswordChangeRequired);
    }

    [Fact]
    public void Access_token_flags_a_required_password_change()
    {
        var profile = new UserProfile { UserId = 42, UserName = "u", DisplayName = "U", TenantId = 3, TenantCode = "ACME", TenantName = "Acme", MustChangePassword = true };

        var token = new JwtSecurityTokenHandler().ReadJwtToken(Service.CreateAccessToken(profile, Guid.NewGuid()).Token);

        Assert.Equal("1", token.Claims.Single(c => c.Type == AmsClaimTypes.PasswordChangeRequired).Value);
    }

    [Fact]
    public void Refresh_token_round_trips_tenant_and_hash()
    {
        var issued = Service.CreateRefreshToken(tenantId: 9);

        var parsed = Service.ParseRefreshToken(issued.Token);

        Assert.NotNull(parsed);
        Assert.Equal(9, parsed.TenantId);
        Assert.Equal(issued.Hash, parsed.Hash);
        Assert.Equal(32, parsed.Hash.Length);
    }

    [Fact]
    public void Refresh_tokens_are_unique() =>
        Assert.NotEqual(Service.CreateRefreshToken(1).Token, Service.CreateRefreshToken(1).Token);

    [Theory]
    [InlineData("")]
    [InlineData("no-dot")]
    [InlineData(".secret")]
    [InlineData("abc.secret")]
    [InlineData("0.secret")]
    [InlineData("-1.secret")]
    [InlineData("5.")]
    public void Malformed_refresh_tokens_are_rejected(string token) =>
        Assert.Null(Service.ParseRefreshToken(token));
}
