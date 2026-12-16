using System.Net;
using Microsoft.AspNetCore.Hosting;

namespace Ams.IntegrationTests;

/// <summary>Phase 8: the API serves the built web app, deep links load it, and API paths stay API.</summary>
[Collection(ApiCollection.Name)]
public sealed class WebAppHostingTests(AmsApiFixture fixture) : IDisposable
{
    private readonly string _webRoot = CreateWebRoot();

    private static string CreateWebRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "ams-web-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "static"));
        File.WriteAllText(Path.Combine(root, "index.html"), "<!doctype html><div id=\"root\">AMS app</div>");
        File.WriteAllText(Path.Combine(root, "static", "app-1234.js"), "console.log('app');");
        return root;
    }

    public void Dispose() => Directory.Delete(_webRoot, recursive: true);

    private HttpClient Client() => fixture.Factory.WithWebHostBuilder(b => b.UseWebRoot(_webRoot)).CreateClient();

    [Fact]
    public async Task App_files_and_deep_links_are_served_with_security_headers()
    {
        using var client = Client();

        var home = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, home.StatusCode);
        Assert.Contains("AMS app", await home.Content.ReadAsStringAsync());
        Assert.Equal("no-cache", home.Headers.CacheControl?.ToString());
        Assert.Contains("script-src 'self'", home.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("DENY", home.Headers.GetValues("X-Frame-Options").Single());

        var deepLink = await client.GetAsync("/assets/AST-2026-00001");
        Assert.Equal(HttpStatusCode.OK, deepLink.StatusCode);
        Assert.Contains("AMS app", await deepLink.Content.ReadAsStringAsync());

        var bundle = await client.GetAsync("/static/app-1234.js");
        Assert.Equal(HttpStatusCode.OK, bundle.StatusCode);
        Assert.Contains("immutable", bundle.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task Api_and_health_paths_never_return_the_app()
    {
        using var client = Client();

        var unknownApi = await client.GetAsync("/api/v1/no-such-endpoint");
        Assert.NotEqual(HttpStatusCode.OK, unknownApi.StatusCode);
        Assert.DoesNotContain("AMS app", await unknownApi.Content.ReadAsStringAsync());

        var live = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.DoesNotContain("AMS app", await live.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Page_reloads_do_not_use_up_the_sign_in_limit()
    {
        // The fixture allows 1000 sign-ins a minute; a host with a limit of 2 shows refreshes are not counted against it.
        using var client = fixture.Factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:LoginPerMinute", "2")).CreateClient();
        for (var i = 0; i < 5; i++)
        {
            var refresh = await client.PostAsync("/api/v1/auth/web/refresh", null);
            Assert.NotEqual(HttpStatusCode.TooManyRequests, refresh.StatusCode);
        }
    }
}
