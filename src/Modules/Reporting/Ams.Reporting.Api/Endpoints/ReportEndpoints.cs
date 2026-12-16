using Ams.Infrastructure.Web;
using Ams.Infrastructure.Web.Security;
using Ams.Reporting.Application;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Ams.Reporting.Api.Endpoints;

internal static class ReportEndpoints
{
    private static Dictionary<string, string?> Query(HttpRequest request) =>
        request.Query.ToDictionary(q => q.Key, q => (string?)q.Value.ToString(), StringComparer.OrdinalIgnoreCase);

    public static void MapReportEndpoints(this IEndpointRouteBuilder api)
    {
        var reports = api.MapGroup("/reports").WithTags("Reports");

        reports.MapGet("/", async (IReportService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                Result<IReadOnlyList<ReportInfo>>.Success(await service.CatalogAsync(ct)).ToHttpResult(http, ctx))
            .RequirePermission(ReportingPermissions.View)
            .WithName("Reports.Catalog")
            .WithSummary("The reports you may run, with their filters and columns.")
            .Produces<ApiResponse<IReadOnlyList<ReportInfo>>>();

        reports.MapGet("/overview", async (IReportService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.OverviewAsync(ct)).ToHttpResult(http, ctx))
            .RequirePermission(ReportingPermissions.View)
            .WithName("Reports.Overview")
            .WithSummary("Home dashboard: assets, maintenance, tickets and audits at a glance, with 12 months of trends.")
            .Produces<ApiResponse<Overview>>();

        reports.MapGet("/{key}", async (string key, int? limit, IReportService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.RunAsync(key, Query(http.Request), limit ?? 500, ct)).ToHttpResult(http, ctx))
            .RequirePermission(ReportingPermissions.View)
            .WithName("Reports.Run")
            .WithSummary("Runs a report for the screen (up to limit rows, at most 2,000). Filters are query parameters named as in the catalog.")
            .Produces<ApiResponse<ReportData>>();

        reports.MapGet("/{key}/export", async (string key, string? format, IReportService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
            {
                var file = await service.ExportAsync(key, format ?? "xlsx", Query(http.Request), ct);
                if (!file.IsSuccess)
                {
                    return file.ToHttpResult(http, ctx);
                }

                http.Response.Headers["X-Content-Type-Options"] = "nosniff";
                return Results.File(file.Value.Content, file.Value.ContentType, file.Value.FileName);
            })
            .RequirePermission(ReportingPermissions.View)
            .WithName("Reports.Export")
            .WithSummary("Downloads a report as xlsx (up to 100,000 rows), pdf (up to 10,000) or csv (up to 100,000).");
    }
}
