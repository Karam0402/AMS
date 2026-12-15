using Ams.Configuration.Application.Abstractions;
using Ams.Configuration.Application.Endpoints;
using Ams.Configuration.Domain.Endpoints;
using Ams.Infrastructure.Web;
using Ams.Infrastructure.Web.Security;
using Ams.Infrastructure.Web.Validation;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Ams.Configuration.Api.Endpoints;

internal static class EndpointDesignEndpoints
{
    public static void MapEndpointDesignEndpoints(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/configuration").WithTags("Dynamic API designer").RequirePermission("Configuration.Api.Manage");

        group.MapGet("/procedures", async (IEndpointService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListProceduresAsync(ct)).ToHttpResult(http, ctx))
            .WithName("Configuration.Procedures.List")
            .WithSummary("Stored procedures approved for dynamic endpoints, with their parameters and whether each is usable now.")
            .Produces<ApiResponse<IReadOnlyList<ApprovedProcedure>>>();

        group.MapGet("/endpoints", async (IEndpointService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListAsync(ct)).ToHttpResult(http, ctx))
            .WithName("Configuration.Endpoints.List")
            .WithSummary("Dynamic endpoints in your organisation.")
            .Produces<ApiResponse<IReadOnlyList<EndpointSummary>>>();

        group.MapPost("/endpoints", async (CreateEndpointRequest request, IEndpointService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.CreateAsync(request, ct)).ToHttpResult(http, ctx))
            .Validate<CreateEndpointRequest>()
            .WithName("Configuration.Endpoints.Create")
            .WithSummary("Create a dynamic endpoint. It starts as a draft.")
            .Produces<ApiResponse<EndpointVersionDefinition>>();

        group.MapGet("/endpoints/{code}", async (string code, IEndpointService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.GetAsync(code, ct)).ToHttpResult(http, ctx))
            .WithName("Configuration.Endpoints.Get")
            .WithSummary("An endpoint and its version history.")
            .Produces<ApiResponse<EndpointDetails>>();

        group.MapGet("/endpoints/{code}/draft", async (string code, IEndpointService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.GetDraftAsync(code, ct)).ToHttpResult(http, ctx))
            .WithName("Configuration.Endpoints.GetDraft")
            .WithSummary("The endpoint's current draft.")
            .Produces<ApiResponse<EndpointVersionDefinition>>();

        group.MapPut("/endpoints/{code}/draft", async (string code, SaveEndpointDraftRequest request, IEndpointService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveDraftAsync(code, request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveEndpointDraftRequest>()
            .WithName("Configuration.Endpoints.SaveDraft")
            .WithSummary("Save the draft. Name, description and on/off apply at once; the definition applies when published.")
            .Produces<ApiResponse<DraftSaved>>();

        group.MapPost("/endpoints/{code}/publish", async (string code, PublishEndpointRequest request, IEndpointService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.PublishAsync(code, request, ct)).ToHttpResult(http, ctx))
            .WithName("Configuration.Endpoints.Publish")
            .WithSummary("Check the draft against the approved procedures and publish it. Returns every problem found if it can't be published.")
            .Produces<ApiResponse<PublishedVersion>>();
    }
}
