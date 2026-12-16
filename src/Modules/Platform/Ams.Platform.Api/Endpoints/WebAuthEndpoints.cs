using Ams.Infrastructure.Web;
using Ams.Infrastructure.Web.Security;
using Ams.Infrastructure.Web.Validation;
using Ams.Platform.Application.Auth;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Ams.Platform.Api.Endpoints;

/// <summary>What the browser app receives after signing in or refreshing. The refresh token never reaches script: it lives in an HttpOnly cookie.</summary>
public sealed record WebSessionResponse(string AccessToken, DateTime AccessTokenExpiresAt, AuthenticatedUser User)
{
    public string TokenType => "Bearer";
}

/// <summary>
/// Sign-in for the AMS web app. Same rules as /auth, but the refresh token is kept in a Secure, HttpOnly,
/// SameSite=Strict cookie scoped to these endpoints. Refresh and sign-out also need the X-AMS-Client header,
/// which a cross-site form cannot send, as a second guard against request forgery.
/// </summary>
internal static class WebAuthEndpoints
{
    public const string CookieName = "ams_rt";
    public const string ClientHeader = "X-AMS-Client";

    public static void MapWebAuthEndpoints(this IEndpointRouteBuilder api)
    {
        var web = api.MapGroup("/auth/web").AllowAnonymous().AllowWhilePasswordChangeRequired();

        web.MapPost("/login", async (LoginRequest request, IAuthService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                ToWebSession(await service.LoginAsync(request, ct), http, ctx))
            .Validate<LoginRequest>()
            .RequireRateLimiting(WebServiceCollectionExtensions.LoginRateLimitPolicy)
            .WithName("Platform.Auth.WebLogin")
            .WithSummary("Browser sign-in: returns an access token and sets the refresh cookie.")
            .Produces<ApiResponse<WebSessionResponse>>()
            .Produces<ApiResponse<object>>(StatusCodes.Status401Unauthorized);

        // Refresh and sign-out run under the general request limit: the strict sign-in limit is per network address, and offices
        // often share one, so counting page reloads against it would lock everyone out.
        web.MapPost("/refresh", async (IAuthService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
            {
                if (ReadCookie(http) is not { } token)
                {
                    return MissingSession(http, ctx);
                }

                var result = await service.RefreshAsync(new RefreshRequest(token), ct);
                if (result.IsFailure)
                {
                    DeleteCookie(http);
                }

                return ToWebSession(result, http, ctx);
            })
            .WithName("Platform.Auth.WebRefresh")
            .WithSummary("Browser refresh: uses the refresh cookie (each works once) and sets a new one.")
            .Produces<ApiResponse<WebSessionResponse>>()
            .Produces<ApiResponse<object>>(StatusCodes.Status401Unauthorized);

        web.MapPost("/logout", async (IAuthService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
            {
                if (!HasClientHeader(http))
                {
                    return MissingSession(http, ctx);
                }

                var token = http.Request.Cookies[CookieName];
                DeleteCookie(http);
                return string.IsNullOrEmpty(token) || token.Length > 200
                    ? Result.Success().ToHttpResult(http, ctx)
                    : (await service.LogoutAsync(new RefreshRequest(token), ct)).ToHttpResult(http, ctx);
            })
            .WithName("Platform.Auth.WebLogout")
            .WithSummary("Browser sign-out: revokes the refresh cookie's session and clears the cookie.");
    }

    private static string? ReadCookie(HttpContext http)
    {
        var token = http.Request.Cookies[CookieName];
        return HasClientHeader(http) && !string.IsNullOrEmpty(token) && token.Length <= 200 ? token : null;
    }

    private static bool HasClientHeader(HttpContext http) =>
        string.Equals(http.Request.Headers[ClientHeader], "web", StringComparison.Ordinal);

    private static IResult MissingSession(HttpContext http, IRequestContext ctx) =>
        Result.Failure(Error.Unauthorized("SESSION_EXPIRED", "Your session has ended. Please sign in again.")).ToHttpResult(http, ctx);

    private static IResult ToWebSession(Result<AuthTokensResponse> result, HttpContext http, IRequestContext ctx)
    {
        if (result.IsFailure)
        {
            return Result.Failure(result.Errors).ToHttpResult(http, ctx);
        }

        var tokens = result.Value;
        http.Response.Cookies.Append(CookieName, tokens.RefreshToken, CookieOptions(http, tokens.RefreshTokenExpiresAt));
        return Result.Success(new WebSessionResponse(tokens.AccessToken, tokens.AccessTokenExpiresAt, tokens.User)).ToHttpResult(http, ctx);
    }

    private static void DeleteCookie(HttpContext http) =>
        http.Response.Cookies.Delete(CookieName, CookieOptions(http, null));

    private static CookieOptions CookieOptions(HttpContext http, DateTime? expiresAt)
    {
        // Scope the cookie to /api/v{n}/auth/web so it is sent only to these three endpoints.
        var path = http.Request.PathBase + http.Request.Path;
        var scope = path.ToString();
        scope = scope[..scope.LastIndexOf('/')];
        return new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = scope,
            Expires = expiresAt is { } e ? new DateTimeOffset(DateTime.SpecifyKind(e, DateTimeKind.Utc)) : null,
            IsEssential = true,
        };
    }
}
