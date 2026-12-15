using Ams.Configuration.Application.Abstractions;
using Ams.Configuration.Application.Records;
using Ams.Infrastructure.Web;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Ams.Configuration.Api.Endpoints;

/// <summary>Records of published forms. Permissions are per form (Form.{CODE}.View/Create/Edit/Delete) and checked by the service.</summary>
internal static class RecordEndpoints
{
    public static void MapRecordEndpoints(this IEndpointRouteBuilder api)
    {
        var forms = api.MapGroup("/forms/{code}").RequireAuthorization().WithTags("Form records");

        forms.MapGet("/definition", async (string code, IRecordService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.GetPublishedDefinitionAsync(code, ct)).ToHttpResult(http, ctx))
            .WithName("Forms.Definition.Get")
            .WithSummary("The published layout and rules of a form, used to render it.")
            .Produces<ApiResponse<FormVersionDefinition>>();

        forms.MapGet("/records", async (string code, string? search, int? page, int? pageSize, IRecordService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListAsync(code, search, page ?? 1, pageSize ?? 25, ct)).ToHttpResult(http, ctx, list => list.PageInfo))
            .WithName("Forms.Records.List")
            .WithSummary("Records of a form, newest first. Search matches the record number and searchable fields.")
            .Produces<ApiResponse<PagedList<FormRecord>>>();

        forms.MapPost("/records", async (string code, SaveRecordRequest request, IRecordService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.CreateAsync(code, request, ct)).ToHttpResult(http, ctx))
            .WithName("Forms.Records.Create")
            .WithSummary("Create a record. Data is checked against the published form.")
            .Produces<ApiResponse<FormRecord>>();

        forms.MapGet("/records/{id:guid}", async (string code, Guid id, IRecordService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.GetAsync(code, id, ct)).ToHttpResult(http, ctx))
            .WithName("Forms.Records.Get")
            .WithSummary("One record.")
            .Produces<ApiResponse<FormRecord>>();

        forms.MapPut("/records/{id:guid}", async (string code, Guid id, SaveRecordRequest request, IRecordService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.UpdateAsync(code, id, request, ct)).ToHttpResult(http, ctx))
            .WithName("Forms.Records.Update")
            .WithSummary("Replace a record's data. Send the rowVersion you loaded; 409 RECORD_CHANGED means someone saved first.")
            .Produces<ApiResponse<FormRecord>>();

        forms.MapDelete("/records/{id:guid}", async (string code, Guid id, string? rowVersion, IRecordService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.DeleteAsync(code, id, rowVersion, ct)).ToHttpResult(http, ctx))
            .WithName("Forms.Records.Delete")
            .WithSummary("Delete a record (kept in history). Pass ?rowVersion= from the record you loaded.");

        forms.MapGet("/records/{id:guid}/history", async (string code, Guid id, IRecordService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.HistoryAsync(code, id, ct)).ToHttpResult(http, ctx))
            .WithName("Forms.Records.History")
            .WithSummary("Every change to a record, newest first.")
            .Produces<ApiResponse<IReadOnlyList<FormRecordChange>>>();
    }
}
