using Ams.Infrastructure.Web.Middleware;

namespace Ams.UnitTests.Web;

public class CorrelationIdTests
{
    [Theory]
    [InlineData("demo-trace-0001", true)]
    [InlineData("3f2a9c1e5b7d4e8a9c217d4e5f6a8b90", true)]
    [InlineData("short", false)]
    [InlineData("has spaces in it", false)]
    [InlineData("line\nbreak-injection", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_safe_correlation_ids_are_accepted(string? value, bool expected) =>
        Assert.Equal(expected, CorrelationIdMiddleware.IsValid(value));

    [Fact]
    public void Rejects_ids_longer_than_64_characters() =>
        Assert.False(CorrelationIdMiddleware.IsValid(new string('a', 65)));
}
