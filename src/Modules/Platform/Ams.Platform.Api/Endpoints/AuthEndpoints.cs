using Ams.Infrastructure.Web;
using Ams.Infrastructure.Web.Security;
using Ams.Infrastructure.Web.Validation;
using Ams.Platform.Application.Auth;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Ams.Platform.Api.Endpoints;

internal static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder api)
    {
        var auth = api.MapGroup("/auth").AllowAnonymous().AllowWhilePasswordChangeRequired();

        auth.MapPost("/login", async (LoginRequest request, IAuthService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.LoginAsync(request, ct)).ToHttpResult(http, ctx))
            .Validate<LoginRequest>()
            .RequireRateLimiting(WebServiceCollectionExtensions.LoginRateLimitPolicy)
            .WithName("Platform.Auth.Login")
            .WithSummary("Sign in with organisation code, user name and password.")
            .Produces<ApiResponse<AuthTokensResponse>>()
            .Produces<ApiResponse<object>>(StatusCodes.Status401Unauthorized);

        // Refresh and sign-out run under the general request limit: the strict sign-in limit is per network address, and offices
        // often share one, so counting page reloads against it would lock everyone out.
        auth.MapPost("/refresh", async (RefreshRequest request, IAuthService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.RefreshAsync(request, ct)).ToHttpResult(http, ctx))
            .Validate<RefreshRequest>()
            .WithName("Platform.Auth.Refresh")
            .WithSummary("Exchange a refresh token for new tokens. Each refresh token works once.")
            .Produces<ApiResponse<AuthTokensResponse>>();

        auth.MapPost("/logout", async (RefreshRequest request, IAuthService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.LogoutAsync(request, ct)).ToHttpResult(http, ctx))
            .Validate<RefreshRequest>()
            .WithName("Platform.Auth.Logout")
            .WithSummary("Sign out: revokes the refresh token and every token issued from the same sign-in.");
    }
}
