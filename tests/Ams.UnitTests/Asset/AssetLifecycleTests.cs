using Ams.Asset.Domain;

namespace Ams.UnitTests.Asset;

public class AssetLifecycleTests
{
    [Theory]
    [InlineData("InStore", "Allocate", null, false, true)]
    [InlineData("InStore", "Return", null, false, false)]
    [InlineData("Allocated", "Return", null, true, true)]
    [InlineData("Allocated", "Allocate", null, true, false)]
    [InlineData("Allocated", "Dispose", null, true, false)]
    [InlineData("InStore", "StatusChange", "InRepair", false, true)]
    [InlineData("InStore", "StatusChange", "Allocated", false, false)]
    [InlineData("InRepair", "StatusChange", "Allocated", true, true)]
    [InlineData("InRepair", "StatusChange", "Allocated", false, false)]
    [InlineData("Lost", "Dispose", null, false, true)]
    [InlineData("Disposed", "StatusChange", "InStore", false, false)]
    [InlineData("InStore", "StatusChange", null, false, false)]
    public void Check_allows_only_the_documented_steps(string status, string action, string? toStatus, bool assigned, bool allowed) =>
        Assert.Equal(allowed, AssetLifecycle.Check(status, action, toStatus, assigned) is null);

    [Fact]
    public void A_disposed_asset_offers_nothing()
    {
        Assert.Empty(AssetLifecycle.AllowedActions(AssetStatus.Disposed));
        Assert.Empty(AssetLifecycle.StatusChangeTargets(AssetStatus.Disposed, false));
    }

    [Theory]
    [InlineData(" ast-000001 ", true, "AST-000001")]
    [InlineData("A/B", false, "")]
    [InlineData("", false, "")]
    public void Tags_are_normalised(string input, bool ok, string expected)
    {
        Assert.Equal(ok, AssetCodes.TryTag(input, out var tag));
        if (ok)
        {
            Assert.Equal(expected, tag);
        }
    }
}
