using Ams.Infrastructure.Web.Context;
using Ams.Platform.Application.Abstractions;
using Ams.Platform.Application.Auth;
using Ams.Platform.Domain.Tenants;
using Ams.Platform.Domain.Users;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Ams.UnitTests.Platform;

public class AuthServiceTests
{
    private readonly ITenantRepository _tenants = Substitute.For<ITenantRepository>();
    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly IRefreshTokenRepository _refresh = Substitute.For<IRefreshTokenRepository>();
    private readonly ITokenService _tokens = Substitute.For<ITokenService>();
    private readonly IPasswordService _passwords = Substitute.For<IPasswordService>();
    private readonly ISecurityEventLogger _log = Substitute.For<ISecurityEventLogger>();
    private readonly RequestContext _context = new();
    private readonly AuthService _service;

    private static readonly Tenant Demo = new() { TenantId = 1, Code = "DEMO", Name = "Demo", Status = TenantStatus.Active };

    public AuthServiceTests()
    {
        _service = new AuthService(_tenants, _users, _refresh, _tokens, _passwords, _log, _context, _context,
            Options.Create(new AuthOptions { MaxFailedAttempts = 5, LockoutMinutes = 15 }), TimeProvider.System);
        _tokens.CreateAccessToken(Arg.Any<UserProfile>(), Arg.Any<Guid>()).Returns(new AccessToken("jwt", DateTime.UtcNow.AddMinutes(15)));
        _tokens.CreateRefreshToken(Arg.Any<int>()).Returns(new IssuedRefreshToken("1.abc", new byte[32], DateTime.UtcNow.AddDays(7)));
    }

    private static UserAccount User(bool active = true, DateTime? lockedUntil = null, bool mustChange = false, DateTime? tempExpires = null, int? maxFailed = null) => new()
    {
        UserId = 10, TenantId = 1, UserName = "admin", DisplayName = "Admin", PasswordHash = "hash", IsActive = active, LockoutEndUtc = lockedUntil,
        MustChangePassword = mustChange, TempPasswordExpiresAt = tempExpires, MaxFailedAttempts = maxFailed, LockoutMinutes = maxFailed is null ? null : 30,
    };

    private static UserProfile Profile => new() { UserId = 10, UserName = "admin", DisplayName = "Admin", TenantId = 1, TenantCode = "DEMO", TenantName = "Demo" };

    [Fact]
    public async Task Unknown_tenant_returns_generic_error_and_never_sets_tenant()
    {
        var result = await _service.LoginAsync(new LoginRequest("NOPE", "admin", "x"), CancellationToken.None);

        Assert.Equal("INVALID_CREDENTIALS", result.FirstError.Code);
        Assert.Null(_context.TenantId);
        await _users.DidNotReceiveWithAnyArgs().GetForLoginAsync(default!, default);
    }

    [Fact]
    public async Task Suspended_tenant_cannot_sign_in()
    {
        _tenants.GetByCodeAsync("DEMO", Arg.Any<CancellationToken>()).Returns(new Tenant { TenantId = 1, Code = "DEMO", Name = "Demo", Status = TenantStatus.Suspended });

        var result = await _service.LoginAsync(new LoginRequest("DEMO", "admin", "x"), CancellationToken.None);

        Assert.Equal("INVALID_CREDENTIALS", result.FirstError.Code);
    }

    [Fact]
    public async Task Unknown_user_and_wrong_password_return_the_same_error()
    {
        _tenants.GetByCodeAsync("DEMO", Arg.Any<CancellationToken>()).Returns(Demo);
        var unknown = await _service.LoginAsync(new LoginRequest("DEMO", "ghost", "x"), CancellationToken.None);

        _users.GetForLoginAsync("ADMIN", Arg.Any<CancellationToken>()).Returns(User());
        _passwords.Verify("hash", "bad").Returns(PasswordCheck.Failed);
        _users.RecordLoginResultAsync(10, false, 5, 15, null, Arg.Any<CancellationToken>()).Returns(new LoginAttemptOutcome(1, null));
        var wrong = await _service.LoginAsync(new LoginRequest("DEMO", "admin", "bad"), CancellationToken.None);

        Assert.Equal(unknown.FirstError, wrong.FirstError);
    }

    [Fact]
    public async Task Fifth_wrong_password_locks_the_account()
    {
        _tenants.GetByCodeAsync("DEMO", Arg.Any<CancellationToken>()).Returns(Demo);
        _users.GetForLoginAsync("ADMIN", Arg.Any<CancellationToken>()).Returns(User());
        _passwords.Verify("hash", "bad").Returns(PasswordCheck.Failed);
        _users.RecordLoginResultAsync(10, false, 5, 15, null, Arg.Any<CancellationToken>())
            .Returns(new LoginAttemptOutcome(0, DateTime.UtcNow.AddMinutes(15)));

        var result = await _service.LoginAsync(new LoginRequest("DEMO", "admin", "bad"), CancellationToken.None);

        Assert.Equal("ACCOUNT_LOCKED", result.FirstError.Code);
        await _log.Received().LogAsync(Arg.Is<SecurityEvent>(e => e.EventType == SecurityEventTypes.LockedOut), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Locked_account_is_refused_even_with_correct_password()
    {
        _tenants.GetByCodeAsync("DEMO", Arg.Any<CancellationToken>()).Returns(Demo);
        _users.GetForLoginAsync("ADMIN", Arg.Any<CancellationToken>()).Returns(User(lockedUntil: DateTime.UtcNow.AddMinutes(5)));

        var result = await _service.LoginAsync(new LoginRequest("DEMO", "admin", "right"), CancellationToken.None);

        Assert.Equal("ACCOUNT_LOCKED", result.FirstError.Code);
        _passwords.DidNotReceiveWithAnyArgs().Verify(default!, default!);
    }

    [Fact]
    public async Task Inactive_user_cannot_sign_in()
    {
        _tenants.GetByCodeAsync("DEMO", Arg.Any<CancellationToken>()).Returns(Demo);
        _users.GetForLoginAsync("ADMIN", Arg.Any<CancellationToken>()).Returns(User(active: false));

        var result = await _service.LoginAsync(new LoginRequest("DEMO", "admin", "right"), CancellationToken.None);

        Assert.Equal("INVALID_CREDENTIALS", result.FirstError.Code);
    }

    [Fact]
    public async Task Successful_login_issues_tokens_and_binds_the_request_to_the_tenant()
    {
        _tenants.GetByCodeAsync("DEMO", Arg.Any<CancellationToken>()).Returns(Demo);
        _users.GetForLoginAsync("ADMIN", Arg.Any<CancellationToken>()).Returns(User());
        _passwords.Verify("hash", "right").Returns(PasswordCheck.Success);
        _users.GetProfileAsync(10, Arg.Any<CancellationToken>()).Returns(Profile);

        var result = await _service.LoginAsync(new LoginRequest(" DEMO ", "Admin", "right"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("jwt", result.Value.AccessToken);
        Assert.Equal(1, _context.TenantId);
        Assert.Equal(10, _context.UserId);
        await _refresh.Received(1).CreateAsync(10, Arg.Any<byte[]>(), Arg.Any<Guid>(), Arg.Any<DateTime>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reused_refresh_token_is_refused_and_logged()
    {
        _tokens.ParseRefreshToken("1.old").Returns(new ParsedRefreshToken(1, new byte[32]));
        _refresh.RotateAsync(Arg.Any<byte[]>(), Arg.Any<byte[]>(), Arg.Any<DateTime>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(new RefreshRotation(RefreshRotationStatus.Reused, 10));

        var result = await _service.RefreshAsync(new RefreshRequest("1.old"), CancellationToken.None);

        Assert.Equal("INVALID_REFRESH_TOKEN", result.FirstError.Code);
        await _log.Received().LogAsync(Arg.Is<SecurityEvent>(e => e.EventType == SecurityEventTypes.TokenReuseDetected), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Expired_temporary_password_is_refused_after_the_password_check()
    {
        _tenants.GetByCodeAsync("DEMO", Arg.Any<CancellationToken>()).Returns(Demo);
        _users.GetForLoginAsync("ADMIN", Arg.Any<CancellationToken>()).Returns(User(mustChange: true, tempExpires: DateTime.UtcNow.AddMinutes(-1)));
        _passwords.Verify("hash", "temp").Returns(PasswordCheck.Success);

        var result = await _service.LoginAsync(new LoginRequest("DEMO", "admin", "temp"), CancellationToken.None);

        Assert.Equal("TEMP_PASSWORD_EXPIRED", result.FirstError.Code);
        await _refresh.DidNotReceiveWithAnyArgs().CreateAsync(default, default!, default, default, default, default, default);
    }

    [Fact]
    public async Task Expired_temporary_password_with_wrong_password_gives_the_generic_error()
    {
        _tenants.GetByCodeAsync("DEMO", Arg.Any<CancellationToken>()).Returns(Demo);
        _users.GetForLoginAsync("ADMIN", Arg.Any<CancellationToken>()).Returns(User(mustChange: true, tempExpires: DateTime.UtcNow.AddMinutes(-1)));
        _passwords.Verify("hash", "guess").Returns(PasswordCheck.Failed);
        _users.RecordLoginResultAsync(10, false, Arg.Any<int>(), Arg.Any<int>(), null, Arg.Any<CancellationToken>()).Returns(new LoginAttemptOutcome(1, null));

        var result = await _service.LoginAsync(new LoginRequest("DEMO", "admin", "guess"), CancellationToken.None);

        Assert.Equal("INVALID_CREDENTIALS", result.FirstError.Code);
    }

    [Fact]
    public async Task Tenant_lockout_settings_override_the_defaults()
    {
        _tenants.GetByCodeAsync("DEMO", Arg.Any<CancellationToken>()).Returns(Demo);
        _users.GetForLoginAsync("ADMIN", Arg.Any<CancellationToken>()).Returns(User(maxFailed: 3));
        _passwords.Verify("hash", "guess").Returns(PasswordCheck.Failed);
        _users.RecordLoginResultAsync(10, false, 3, 30, null, Arg.Any<CancellationToken>()).Returns(new LoginAttemptOutcome(1, null));

        await _service.LoginAsync(new LoginRequest("DEMO", "admin", "guess"), CancellationToken.None);

        await _users.Received(1).RecordLoginResultAsync(10, false, 3, 30, null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Login_reports_that_the_password_must_be_changed()
    {
        _tenants.GetByCodeAsync("DEMO", Arg.Any<CancellationToken>()).Returns(Demo);
        _users.GetForLoginAsync("ADMIN", Arg.Any<CancellationToken>()).Returns(User(mustChange: true, tempExpires: DateTime.UtcNow.AddHours(1)));
        _passwords.Verify("hash", "temp").Returns(PasswordCheck.Success);
        _users.GetProfileAsync(10, Arg.Any<CancellationToken>()).Returns(new UserProfile
        {
            UserId = 10, UserName = "admin", DisplayName = "Admin", TenantId = 1, TenantCode = "DEMO", TenantName = "Demo", MustChangePassword = true,
        });

        var result = await _service.LoginAsync(new LoginRequest("DEMO", "admin", "temp"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.User.MustChangePassword);
    }
}
