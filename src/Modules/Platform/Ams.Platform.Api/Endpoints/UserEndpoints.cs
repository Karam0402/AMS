using Ams.Infrastructure.Web;
using Ams.Infrastructure.Web.Security;
using Ams.Platform.Application.Abstractions;
using Ams.Platform.Application.Users;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Ams.Platform.Api.Endpoints;

internal static class UserEndpoints
{
    public static void MapUserEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/me", async (IUserQueries queries, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await queries.GetCurrentUserAsync(ct)).ToHttpResult(http, ctx))
            .RequireAuthorization()
            .WithName("Platform.Me.Get")
            .WithSummary("The signed-in user's profile, roles and permissions.")
            .Produces<ApiResponse<CurrentUserResponse>>();

        api.MapGet("/platform/users", async (string? search, int? page, int? pageSize, IUserQueries queries, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await queries.ListAsync(search, page ?? 1, pageSize ?? 25, ct)).ToHttpResult(http, ctx, list => list.PageInfo))
            .RequirePermission("Platform.Users.Read")
            .WithName("Platform.Users.List")
            .WithSummary("Users in your organisation, paged.")
            .Produces<ApiResponse<PagedList<UserListItem>>>();
    }
}
