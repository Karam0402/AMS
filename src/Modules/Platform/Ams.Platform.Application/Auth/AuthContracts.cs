using FluentValidation;

namespace Ams.Platform.Application.Auth;

public sealed record LoginRequest(string TenantCode, string UserName, string Password);

public sealed record RefreshRequest(string RefreshToken);

public sealed record AuthTokensResponse(
    string AccessToken,
    DateTime AccessTokenExpiresAt,
    string RefreshToken,
    DateTime RefreshTokenExpiresAt,
    AuthenticatedUser User)
{
    public string TokenType => "Bearer";
}

/// <summary>The signed-in user. When MustChangePassword is true, only /me, /me/password and sign-out work until the password is changed.</summary>
public sealed record AuthenticatedUser(Guid UserId, string UserName, string DisplayName, string TenantCode, string TenantName, bool MustChangePassword = false);

/// <summary>Product defaults for lockout, used when a tenant has no settings row.</summary>
public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    public int MaxFailedAttempts { get; set; } = 5;

    public int LockoutMinutes { get; set; } = 15;
}

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.TenantCode).NotEmpty().MaximumLength(50).Matches("^[A-Za-z0-9_-]+$").WithErrorCode("INVALID_TENANT_CODE");
        RuleFor(x => x.UserName).NotEmpty().MaximumLength(100).WithErrorCode("INVALID_USER_NAME");
        RuleFor(x => x.Password).NotEmpty().MaximumLength(256).WithErrorCode("INVALID_PASSWORD");
    }
}

public sealed class RefreshRequestValidator : AbstractValidator<RefreshRequest>
{
    public RefreshRequestValidator()
    {
        RuleFor(x => x.RefreshToken).NotEmpty().MaximumLength(200).WithErrorCode("INVALID_REFRESH_TOKEN");
    }
}
