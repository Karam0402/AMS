using System.Net;
using System.Net.Http.Json;

namespace Ams.IntegrationTests;

[Collection(ApiCollection.Name)]
public class AuthenticationTests(AmsApiFixture fixture)
{
    [Fact]
    public async Task Health_check_reports_database_ready()
    {
        var response = await fixture.Factory.CreateClient().GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Admin_signs_in_and_sees_profile_and_permissions()
    {
        var client = fixture.Factory.CreateClient();
        var (access, _) = await client.SignInAsync("DEMO", "admin", AmsApiFixture.AdminPassword);

        var me = await client.WithToken(access).GetAsync("/api/v1/me");
        var body = await me.ReadEnvelopeAsync();

        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Equal("DEMO", body.GetProperty("data").GetProperty("profile").GetProperty("tenantCode").GetString());
        Assert.Contains(body.GetProperty("data").GetProperty("permissions").EnumerateArray(), p => p.GetString() == "Platform.Users.Read");
        Assert.True(me.Headers.Contains("X-Correlation-Id"));
    }

    [Fact]
    public async Task Wrong_password_and_unknown_tenant_get_the_same_answer()
    {
        var client = fixture.Factory.CreateClient();

        var wrong = await client.LoginAsync("ACME", "admin", "not-the-password");
        var unknown = await client.LoginAsync("NO_SUCH_TENANT", "admin", "x");

        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.Equal("INVALID_CREDENTIALS", (await wrong.ReadEnvelopeAsync()).ErrorCode());
        Assert.Equal("INVALID_CREDENTIALS", (await unknown.ReadEnvelopeAsync()).ErrorCode());
    }

    [Fact]
    public async Task Account_locks_after_five_failed_attempts()
    {
        var client = fixture.Factory.CreateClient();
        for (var i = 0; i < 4; i++)
        {
            await client.LoginAsync("LOCKTEST", "admin", "wrong");
        }

        var fifth = await client.LoginAsync("LOCKTEST", "admin", "wrong");
        var correctAfterLock = await client.LoginAsync("LOCKTEST", "admin", AmsApiFixture.AdminPassword);

        Assert.Equal("ACCOUNT_LOCKED", (await fifth.ReadEnvelopeAsync()).ErrorCode());
        Assert.Equal("ACCOUNT_LOCKED", (await correctAfterLock.ReadEnvelopeAsync()).ErrorCode());
    }

    [Fact]
    public async Task Invalid_request_returns_field_errors()
    {
        var response = await fixture.Factory.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new { tenantCode = "", userName = "admin" });
        var body = await response.ReadEnvelopeAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(body.GetProperty("errors").EnumerateArray(), e => e.GetProperty("field").GetString() == "TenantCode");
    }

    [Fact]
    public async Task Protected_endpoint_without_token_returns_401_envelope()
    {
        var response = await fixture.Factory.CreateClient().GetAsync("/api/v1/platform/users");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("UNAUTHENTICATED", (await response.ReadEnvelopeAsync()).ErrorCode());
    }

    [Fact]
    public async Task User_without_permission_gets_403()
    {
        var client = fixture.Factory.CreateClient();
        var (access, _) = await client.SignInAsync("DEMO", "reader", AmsApiFixture.ReaderPassword);

        var response = await client.WithToken(access).GetAsync("/api/v1/platform/users");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("PERMISSION_DENIED", (await response.ReadEnvelopeAsync()).ErrorCode());
    }

    [Fact]
    public async Task Refresh_token_works_once_and_reuse_revokes_the_whole_session()
    {
        var client = fixture.Factory.CreateClient();
        var (_, refresh1) = await client.SignInAsync("ACME", "admin", AmsApiFixture.AdminPassword);

        var first = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = refresh1 });
        var refresh2 = (await first.ReadEnvelopeAsync()).GetProperty("data").GetProperty("refreshToken").GetString();
        var reuse = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = refresh1 });
        var afterReuse = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = refresh2 });

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, afterReuse.StatusCode);
    }

    [Fact]
    public async Task Logout_revokes_the_refresh_token()
    {
        var client = fixture.Factory.CreateClient();
        var (_, refresh) = await client.SignInAsync("DEMO", "admin", AmsApiFixture.AdminPassword);

        var logout = await client.PostAsJsonAsync("/api/v1/auth/logout", new { refreshToken = refresh });
        var refreshAfter = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = refresh });

        Assert.Equal(HttpStatusCode.OK, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, refreshAfter.StatusCode);
    }
}
