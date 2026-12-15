using Ams.Platform.Application.Abstractions;
using Ams.Platform.Infrastructure.Security;

namespace Ams.UnitTests.Platform;

public class PasswordServiceTests
{
    private readonly PasswordService _service = new();

    [Fact]
    public void Correct_password_verifies()
    {
        var hash = _service.Hash("Correct horse 1!");

        Assert.Equal(PasswordCheck.Success, _service.Verify(hash, "Correct horse 1!"));
        Assert.Equal(PasswordCheck.Failed, _service.Verify(hash, "wrong"));
    }

    [Fact]
    public void Corrupt_hash_fails_safely() =>
        Assert.Equal(PasswordCheck.Failed, _service.Verify("not-a-hash", "anything"));
}
