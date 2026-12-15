using Ams.Configuration.Application.Abstractions;
using Ams.Configuration.Application.Lookups;
using Ams.Infrastructure.Web;
using Ams.Infrastructure.Web.Security;
using Ams.Infrastructure.Web.Validation;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Ams.Configuration.Api.Endpoints;

internal static class LookupEndpoints
{
    public static void MapLookupEndpoints(this IEndpointRouteBuilder api)
    {
        var lookups = api.MapGroup("/configuration/lookups").WithTags("Dropdown lists");

        lookups.MapGet("/", async (ILookupService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListAsync(ct)).ToHttpResult(http, ctx))
            .RequirePermission("Configuration.Forms.View")
            .WithName("Configuration.Lookups.List")
            .WithSummary("Dropdown lists in your organisation.")
            .Produces<ApiResponse<IReadOnlyList<LookupListSummary>>>();

        // Anyone signed in can read a list's items: the record forms they fill in need them.
        lookups.MapGet("/{code}", async (string code, ILookupService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.GetAsync(code, ct)).ToHttpResult(http, ctx))
            .RequireAuthorization()
            .WithName("Configuration.Lookups.Get")
            .WithSummary("A dropdown list and its items.")
            .Produces<ApiResponse<LookupListDetails>>();

        lookups.MapPut("/{code}", async (string code, SaveLookupListRequest request, ILookupService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveAsync(code, request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveLookupListRequest>()
            .RequirePermission("Configuration.Lookups.Manage")
            .WithName("Configuration.Lookups.Save")
            .WithSummary("Create or replace a dropdown list. Items left out are deactivated, not deleted.")
            .Produces<ApiResponse<LookupListDetails>>();
    }
}
