using Ams.Audit.Application.Abstractions;
using Ams.Audit.Application.Campaigns;
using Ams.Infrastructure.Web;
using Ams.Infrastructure.Web.Documents;
using Ams.Infrastructure.Web.Security;
using Ams.Infrastructure.Web.Validation;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using P = Ams.Audit.Application.Abstractions.AuditPermissions;

namespace Ams.Audit.Api.Endpoints;

internal static class AuditEndpoints
{
    private static readonly string[] Viewers = [P.Read, P.Manage, P.Conduct, P.Approve];

    public static void MapAuditEndpoints(this IEndpointRouteBuilder api)
    {
        var campaigns = api.MapGroup("/audit/campaigns").WithTags("Asset audit");

        campaigns.MapGet("/", async (string? search, string? status, bool? mine, int? page, int? pageSize, ICampaignService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListAsync(search, status, mine ?? false, page ?? 1, pageSize ?? 25, ct)).ToHttpResult(http, ctx))
            .RequireAnyPermission(Viewers)
            .WithName("Audit.Campaigns.List")
            .WithSummary("Audit campaigns with progress. status: Open (not closed or cancelled) or a status. mine: campaigns you audit. Auditors without the read permission only see their own.")
            .Produces<ApiResponse<PagedList<CampaignListItem>>>();

        campaigns.MapGet("/{code}", async (string code, ICampaignService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.GetAsync(code, ct)).ToHttpResult(http, ctx))
            .RequireAnyPermission(Viewers)
            .WithName("Audit.Campaigns.Get")
            .WithSummary("A campaign with its counts, auditors and the steps you may take now.")
            .Produces<ApiResponse<CampaignDetails>>();

        campaigns.MapPut("/{code}", async (string code, SaveCampaignRequest request, ICampaignService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveAsync(code, request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveCampaignRequest>()
            .RequirePermission(P.Manage)
            .WithName("Audit.Campaigns.Save")
            .WithSummary("Create or change a campaign. The scope and checklist can change only while it is planned; name, end date, instructions and auditors also while in progress.")
            .Produces<ApiResponse<CampaignDetails>>();

        campaigns.MapPost("/{code}/{action:regex(^(start|submit|review|approve|recount|close|cancel)$)}", async (string code, string action, CampaignStepRequest request, ICampaignService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ActAsync(code, action, request, ct)).ToHttpResult(http, ctx))
            .Validate<CampaignStepRequest>()
            .RequireAnyPermission(P.Manage, P.Conduct, P.Approve)
            .WithName("Audit.Campaigns.Step")
            .WithSummary("start (takes the asset snapshot), submit (unscanned become missing), review, approve, recount (with remarks), close, cancel (with remarks).")
            .Produces<ApiResponse<CampaignDetails>>();

        campaigns.MapGet("/{code}/items", async (string code, string? filter, string? search, int? page, int? pageSize, ICampaignService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ItemsAsync(code, filter, search, page ?? 1, pageSize ?? 50, ct)).ToHttpResult(http, ctx))
            .RequireAnyPermission(Viewers)
            .WithName("Audit.Items.List")
            .WithSummary("The campaign's assets and finds. filter: All, Pending, Found, Missing, Unregistered, Discrepancy, Unresolved.")
            .Produces<ApiResponse<PagedList<AuditItem>>>();

        campaigns.MapPost("/{code}/scan", async (string code, ScanRequest request, ICampaignService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ScanAsync(code, request, ct)).ToHttpResult(http, ctx))
            .Validate<ScanRequest>()
            .RequireAnyPermission(P.Manage, P.Conduct)
            .WithName("Audit.Items.Scan")
            .WithSummary("Record a scan. Outcome: Verified, AlreadyScanned (send again with confirmDuplicate to count a second item with the same tag), Duplicate, OutOfScope or Unregistered.")
            .Produces<ApiResponse<ScanOutcome>>();

        campaigns.MapPut("/{code}/items/{itemId:long}", async (string code, long itemId, SetItemRequest request, ICampaignService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SetItemAsync(code, itemId, request, ct)).ToHttpResult(http, ctx))
            .Validate<SetItemRequest>()
            .RequireAnyPermission(P.Manage, P.Conduct)
            .WithName("Audit.Items.Set")
            .WithSummary("Set an item's result by hand while counting: Found (with condition, location, owner), Missing or Pending.")
            .Produces<ApiResponse<AuditItem>>();

        campaigns.MapPost("/{code}/items/{itemId:long}/resolve", async (string code, long itemId, ResolveItemRequest request, ICampaignService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ResolveAsync(code, itemId, request, ct)).ToHttpResult(http, ctx))
            .Validate<ResolveItemRequest>()
            .RequirePermission(P.Manage)
            .WithName("Audit.Items.Resolve")
            .WithSummary("Reconcile a discrepancy under review: Accepted, AssetUpdated (moves the asset record to where it was found), SentToRepair, MarkedLost, Registered.")
            .Produces<ApiResponse<AuditItem>>();

        campaigns.MapDocumentEndpoints(
            "Audit",
            "Campaign",
            string.Join('|', Viewers),
            P.Manage + "|" + P.Conduct,
            (ownerId, http, ct) => http.RequestServices.GetRequiredService<ICampaignService>().ExistsAsync(ownerId, ct),
            "Asset audit");

        api.MapGet("/audit/dashboard", async (ICampaignService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.DashboardAsync(ct)).ToHttpResult(http, ctx))
            .RequireAnyPermission(P.Read, P.Manage, P.Approve)
            .WithTags("Asset audit")
            .WithName("Audit.Dashboard")
            .WithSummary("Campaign counts, 12-month accuracy and discrepancies by kind, campaigns in progress, assets not verified in 12 months.")
            .Produces<ApiResponse<AuditDashboard>>();

        api.MapGet("/audit/assets/{tag}/history", async (string tag, ICampaignService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.AssetHistoryAsync(tag, ct)).ToHttpResult(http, ctx))
            .RequireAnyPermission(Viewers)
            .WithTags("Asset audit")
            .WithName("Audit.AssetHistory")
            .WithSummary("The audits one asset was part of and what each found.")
            .Produces<ApiResponse<IReadOnlyList<AssetAuditHistoryItem>>>();
    }
}
