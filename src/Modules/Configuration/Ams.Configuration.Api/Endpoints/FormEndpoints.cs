using Ams.Configuration.Application.Abstractions;
using Ams.Configuration.Application.Forms;
using Ams.Infrastructure.Web;
using Ams.Infrastructure.Web.Security;
using Ams.Infrastructure.Web.Validation;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Ams.Configuration.Api.Endpoints;

internal static class FormEndpoints
{
    public static void MapFormEndpoints(this IEndpointRouteBuilder api)
    {
        var forms = api.MapGroup("/configuration").WithTags("Form Builder");

        forms.MapGet("/field-types", async (IFormService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListFieldTypesAsync(ct)).ToHttpResult(http, ctx))
            .RequirePermission("Configuration.Forms.View")
            .WithName("Configuration.FieldTypes.List")
            .WithSummary("Field types available in the Form Builder.")
            .Produces<ApiResponse<IReadOnlyList<FieldTypeInfo>>>();

        forms.MapGet("/forms", async (string? search, int? page, int? pageSize, IFormService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListAsync(search, page ?? 1, pageSize ?? 25, ct)).ToHttpResult(http, ctx, list => list.PageInfo))
            .RequirePermission("Configuration.Forms.View")
            .WithName("Configuration.Forms.List")
            .WithSummary("Forms in your organisation, paged.")
            .Produces<ApiResponse<PagedList<FormSummary>>>();

        forms.MapPost("/forms", async (CreateFormRequest request, IFormService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.CreateAsync(request, ct)).ToHttpResult(http, ctx))
            .Validate<CreateFormRequest>()
            .RequirePermission("Configuration.Forms.Design")
            .WithName("Configuration.Forms.Create")
            .WithSummary("Create a form. It starts as a draft (version 1).")
            .Produces<ApiResponse<FormVersionDefinition>>();

        forms.MapGet("/forms/{code}", async (string code, IFormService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.GetAsync(code, ct)).ToHttpResult(http, ctx))
            .RequirePermission("Configuration.Forms.View")
            .WithName("Configuration.Forms.Get")
            .WithSummary("A form and its version history.")
            .Produces<ApiResponse<FormDetails>>();

        forms.MapGet("/forms/{code}/draft", async (string code, IFormService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.GetDraftAsync(code, ct)).ToHttpResult(http, ctx))
            .RequirePermission("Configuration.Forms.Design")
            .WithName("Configuration.Forms.GetDraft")
            .WithSummary("The form's current draft, for the builder.")
            .Produces<ApiResponse<FormVersionDefinition>>();

        forms.MapPut("/forms/{code}/draft", async (string code, SaveDraftRequest request, IFormService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveDraftAsync(code, request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveDraftRequest>()
            .RequirePermission("Configuration.Forms.Design")
            .WithName("Configuration.Forms.SaveDraft")
            .WithSummary("Save the draft. Starts a new draft version if the form has none. Send rowVersion to avoid overwriting someone else's changes.")
            .Produces<ApiResponse<DraftSaved>>();

        forms.MapPost("/forms/{code}/publish", async (string code, PublishFormRequest request, IFormService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.PublishAsync(code, request, ct)).ToHttpResult(http, ctx))
            .RequirePermission("Configuration.Forms.Publish")
            .WithName("Configuration.Forms.Publish")
            .WithSummary("Check and publish the draft. Returns every problem found if it can't be published.")
            .Produces<ApiResponse<PublishedVersion>>();

        forms.MapGet("/forms/{code}/versions/{versionNo:int}", async (string code, int versionNo, IFormService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.GetVersionAsync(code, versionNo, ct)).ToHttpResult(http, ctx))
            .RequirePermission("Configuration.Forms.View")
            .WithName("Configuration.Forms.GetVersion")
            .WithSummary("Any version of a form, with its full definition.")
            .Produces<ApiResponse<FormVersionDefinition>>();
    }
}
