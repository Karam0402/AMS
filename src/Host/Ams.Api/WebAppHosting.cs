using Microsoft.Net.Http.Headers;

namespace Ams.Api;

/// <summary>
/// Serves the built React app (wwwroot) from the API in production, so the browser sees one site: the refresh cookie
/// stays first-party and no CORS is needed. In development wwwroot is empty and Vite serves the app instead.
/// </summary>
internal static class WebAppHosting
{
    // Inline styles are allowed because React sets style attributes; scripts come only from this site.
    private const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; font-src 'self'; " +
        "connect-src 'self'; frame-src 'self' blob:; frame-ancestors 'none'; base-uri 'self'; form-action 'self'; object-src 'none'";

    /// <summary>API and health paths never fall back to the app's index.html.</summary>
    public const string AppRoutePattern = "{*path:regex(^(?!api/|health/|openapi/|swagger/).*$)}";

    public static bool HasWebApp(this IWebHostEnvironment environment) =>
        environment.WebRootFileProvider.GetFileInfo("index.html").Exists;

    /// <summary>Security headers on every response. The content security policy is left off Swagger UI, which uses inline scripts.</summary>
    public static void UseAmsSecurityHeaders(this WebApplication app) =>
        app.Use((context, next) =>
        {
            var headers = context.Response.Headers;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            headers["Permissions-Policy"] = "camera=(self), microphone=(), geolocation=(), payment=()";
            if (!context.Request.Path.StartsWithSegments("/swagger", StringComparison.OrdinalIgnoreCase))
            {
                headers.ContentSecurityPolicy = ContentSecurityPolicy;
            }

            return next(context);
        });

    /// <summary>Hashed bundles are cached for a year; index.html is always revalidated so a new release shows at once.</summary>
    public static void UseAmsWebAppFiles(this WebApplication app)
    {
        app.UseDefaultFiles();
        app.UseStaticFiles(new StaticFileOptions
        {
            OnPrepareResponse = file =>
            {
                var cache = file.Context.Request.Path.StartsWithSegments("/static", StringComparison.OrdinalIgnoreCase)
                    ? "public, max-age=31536000, immutable"
                    : "no-cache";
                file.Context.Response.Headers[HeaderNames.CacheControl] = cache;
            },
        });
    }

    /// <summary>Deep links such as /assets/AST-2026-00001 load the app, which then shows the page.</summary>
    public static void MapAmsWebAppFallback(this WebApplication app) =>
        app.MapFallbackToFile(AppRoutePattern, "index.html", new StaticFileOptions
        {
            OnPrepareResponse = file => file.Context.Response.Headers[HeaderNames.CacheControl] = "no-cache",
        }).AllowAnonymous();
}
