using Ams.Infrastructure.Web.Context;
using Ams.Platform.Application.Abstractions;
using Ams.Platform.Application.Account;
using Ams.SharedKernel.Context;
using NSubstitute;

namespace Ams.UnitTests.Platform;

public class AccountServiceTests
{
    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly IPasswordService _passwords = Substitute.For<IPasswordService>();
    private readonly ISecurityEventLogger _log = Substitute.For<ISecurityEventLogger>();
    private readonly AccountService _service;

    public AccountServiceTests()
    {
        var context = new RequestContext();
        ((IRequestContextSetter)context).SetCaller(1, 10, "jsmith");
        _service = new AccountService(_users, _passwords, _log, context);
        _users.GetPasswordStateAsync(10, Arg.Any<CancellationToken>()).Returns(new PasswordState
        {
            UserName = "jsmith", PasswordHash = "current", PasswordMinLength = 10, RecentHashes = ["old1", "old2"],
        });
        _passwords.Verify(Arg.Any<string>(), Arg.Any<string>()).Returns(PasswordCheck.Failed);
        _passwords.Verify("current", "Right-Now-77").Returns(PasswordCheck.Success);
        _passwords.Hash(Arg.Any<string>()).Returns("newhash");
    }

    [Fact]
    public async Task Wrong_current_password_is_refused()
    {
        var result = await _service.ChangePasswordAsync(new ChangePasswordRequest("nope", "Kettle-Moon-42"), null, CancellationToken.None);

        Assert.Equal("WRONG_PASSWORD", result.FirstError.Code);
        await _users.DidNotReceiveWithAnyArgs().ChangePasswordAsync(default!, default, default);
    }

    [Fact]
    public async Task Weak_new_password_is_refused_with_the_broken_rules()
    {
        var result = await _service.ChangePasswordAsync(new ChangePasswordRequest("Right-Now-77", "short"), null, CancellationToken.None);

        Assert.All(result.Errors, e => Assert.Equal("WEAK_PASSWORD", e.Code));
        Assert.True(result.Errors.Count >= 2);
    }

    [Fact]
    public async Task Recent_password_cannot_be_reused()
    {
        _passwords.Verify("old2", "Kettle-Moon-42").Returns(PasswordCheck.Success);

        var result = await _service.ChangePasswordAsync(new ChangePasswordRequest("Right-Now-77", "Kettle-Moon-42"), null, CancellationToken.None);

        Assert.Equal("PASSWORD_REUSED", result.FirstError.Code);
    }

    [Fact]
    public async Task Good_change_keeps_the_current_session()
    {
        var session = Guid.NewGuid();

        var result = await _service.ChangePasswordAsync(new ChangePasswordRequest("Right-Now-77", "Kettle-Moon-42"), session, CancellationToken.None);

        Assert.True(result.IsSuccess);
        await _users.Received(1).ChangePasswordAsync("newhash", session, Arg.Any<CancellationToken>());
        await _log.Received(1).LogAsync(Arg.Is<SecurityEvent>(e => e.EventType == SecurityEventTypes.PasswordChanged), Arg.Any<CancellationToken>());
    }
}
