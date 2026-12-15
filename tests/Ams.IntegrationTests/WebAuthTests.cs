using System.Net;
using System.Net.Http.Json;

namespace Ams.IntegrationTests;

[Collection(ApiCollection.Name)]
public class WebAuthTests(AmsApiFixture fixture)
{
    private static HttpRequestMessage Post(string path, string? cookie, bool clientHeader = true, object? body = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = body is null ? null : JsonContent.Create(body) };
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        if (clientHeader)
        {
            request.Headers.Add("X-AMS-Client", "web");
        }

        return request;
    }

    private static string? RefreshCookie(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.FirstOrDefault(v => v.StartsWith("ams_rt=", StringComparison.Ordinal))
            : null;

    private static string CookiePair(string setCookie) => setCookie.Split(';')[0];

    [Fact]
    public async Task Web_login_sets_a_strict_http_only_cookie_and_hides_the_refresh_token()
    {
        var client = fixture.Factory.CreateClient();
        var response = await client.SendAsync(Post("/api/v1/auth/web/login", null, body: new { tenantCode = "DEMO", userName = "admin", password = AmsApiFixture.AdminPassword }));
        var data = (await response.ReadEnvelopeAsync()).GetProperty("data");
        var cookie = RefreshCookie(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(data.TryGetProperty("refreshToken", out _));
        Assert.False(string.IsNullOrEmpty(data.GetProperty("accessToken").GetString()));
        Assert.NotNull(cookie);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api/v1/auth/web", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Web_refresh_rotates_the_cookie_and_needs_the_client_header()
    {
        var client = fixture.Factory.CreateClient();
        var login = await client.SendAsync(Post("/api/v1/auth/web/login", null, body: new { tenantCode = "DEMO", userName = "admin", password = AmsApiFixture.AdminPassword }));
        var first = CookiePair(RefreshCookie(login)!);

        var noHeader = await client.SendAsync(Post("/api/v1/auth/web/refresh", first, clientHeader: false));
        var refreshed = await client.SendAsync(Post("/api/v1/auth/web/refresh", first));
        var second = CookiePair(RefreshCookie(refreshed)!);
        var reuse = await client.SendAsync(Post("/api/v1/auth/web/refresh", first));

        Assert.Equal(HttpStatusCode.Unauthorized, noHeader.StatusCode);
        Assert.Equal("SESSION_EXPIRED", (await noHeader.ReadEnvelopeAsync()).ErrorCode());
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        Assert.NotEqual(first, second);
        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
    }

    [Fact]
    public async Task Web_logout_clears_the_cookie_and_ends_the_session()
    {
        var client = fixture.Factory.CreateClient();
        var login = await client.SendAsync(Post("/api/v1/auth/web/login", null, body: new { tenantCode = "DEMO", userName = "admin", password = AmsApiFixture.AdminPassword }));
        var cookie = CookiePair(RefreshCookie(login)!);

        var logout = await client.SendAsync(Post("/api/v1/auth/web/logout", cookie));
        var after = await client.SendAsync(Post("/api/v1/auth/web/refresh", cookie));

        Assert.Equal(HttpStatusCode.OK, logout.StatusCode);
        Assert.Contains("expires=Thu, 01 Jan 1970", RefreshCookie(logout)!, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }
}
