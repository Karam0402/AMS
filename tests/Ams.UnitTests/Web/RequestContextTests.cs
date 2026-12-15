using Ams.Infrastructure.Web.Context;

namespace Ams.UnitTests.Web;

public class RequestContextTests
{
    [Fact]
    public void Tenant_cannot_change_once_set()
    {
        var context = new RequestContext();
        context.SetCaller(1, null, null);

        Assert.Throws<InvalidOperationException>(() => context.SetCaller(2, 5, "bob"));
    }

    [Fact]
    public void User_can_be_added_after_tenant_is_resolved()
    {
        var context = new RequestContext();
        context.SetCaller(1, null, null);
        context.SetCaller(1, 7, "admin");

        Assert.Equal(1, context.TenantId);
        Assert.Equal(7, context.UserId);
    }
}
