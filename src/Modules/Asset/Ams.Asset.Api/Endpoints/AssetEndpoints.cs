using Ams.Asset.Application.Abstractions;
using Ams.Asset.Application.Assets;
using Ams.Asset.Domain;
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

namespace Ams.Asset.Api.Endpoints;

internal static class AssetEndpoints
{
    public static void MapAssetEndpoints(this IEndpointRouteBuilder api)
    {
        var assets = api.MapGroup("/asset/assets").WithTags("Assets");

        assets.MapGet("/", async (
                    string? search, string? categoryCode, string? typeCode, string? status, string? statusCode, string? locationCode, string? departmentCode,
                    string? assignedTo, string? vendorCode, int? warrantyWithinDays, string? sortBy, int? page, int? pageSize,
                    IAssetService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SearchAsync(
                    new AssetSearch(search, categoryCode, typeCode, status, statusCode, locationCode, departmentCode, assignedTo, vendorCode, warrantyWithinDays, sortBy),
                    page ?? 1, pageSize ?? 25, ct)).ToHttpResult(http, ctx))
            .RequirePermission("Asset.Assets.Read")
            .WithName("Asset.Assets.Search")
            .WithSummary("Search assets. Category, location and department filters include everything below the chosen node. sortBy: Recent, Name, Tag, Warranty.")
            .Produces<ApiResponse<PagedList<AssetListItem>>>();

        assets.MapPost("/", async (RegisterAssetRequest request, IAssetService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.RegisterAsync(request, ct)).ToHttpResult(http, ctx))
            .Validate<RegisterAssetRequest>()
            .RequirePermission("Asset.Assets.Manage")
            .WithName("Asset.Assets.Register")
            .WithSummary("Register an asset from the asset form. statusCode is a Status master code (default In store, or Allocated when assignedTo is given).")
            .Produces<ApiResponse<AssetDetails>>();

        assets.MapGet("/{tag}", async (string tag, IAssetService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.GetAsync(tag, ct)).ToHttpResult(http, ctx))
            .RequirePermission("Asset.Assets.Read")
            .WithName("Asset.Assets.Get")
            .WithSummary("An asset with the lifecycle steps it allows now.")
            .Produces<ApiResponse<AssetDetails>>();

        assets.MapPut("/{tag}", async (string tag, UpdateAssetRequest request, IAssetService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.UpdateAsync(tag, request, ct)).ToHttpResult(http, ctx))
            .Validate<UpdateAssetRequest>()
            .RequirePermission("Asset.Assets.Manage")
            .WithName("Asset.Assets.Update")
            .WithSummary("Save the asset form. A change of status, location, department or user is recorded in the asset history.")
            .Produces<ApiResponse<AssetDetails>>();

        MapMove(assets, "allocate", AssetAction.Allocate, "Asset.Assets.Move", "Give an in-store asset to a person (userName), optionally at a location and department.");
        MapMove(assets, "return", AssetAction.Return, "Asset.Assets.Move", "Take an asset back into store, optionally recording its condition and store location.");
        MapMove(assets, "transfer", AssetAction.Transfer, "Asset.Assets.Move", "Move an asset to another location, department or person without returning it.");
        MapMove(assets, "status", AssetAction.StatusChange, "Asset.Assets.Move", "Send to repair, mark lost, retire, or bring back into store (status).");
        MapMove(assets, "dispose", AssetAction.Dispose, "Asset.Assets.Dispose", "Dispose of an asset (disposalMethod, disposalValue). This is final.");

        MapBulkMove(assets, "allocate", AssetAction.Allocate, "Asset.Assets.Move", "Allocate many in-store assets at once (Allot): the fields of a single allocate, for every asset in assetTags.");
        MapBulkMove(assets, "transfer", AssetAction.Transfer, "Asset.Assets.Move", "Transfer many assets at once: the fields of a single transfer, for every asset in assetTags.");
        MapBulkMove(assets, "return", AssetAction.Return, "Asset.Assets.Move", "Return many allocated assets to store at once.");
        MapBulkMove(assets, "dispose", AssetAction.Dispose, "Asset.Assets.Dispose", "Dispose of many assets at once (disposalMethod, disposalValue). This is final.");

        assets.MapGet("/{tag}/history", async (string tag, IAssetService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.HistoryAsync(tag, ct)).ToHttpResult(http, ctx))
            .RequirePermission("Asset.Assets.Read")
            .WithName("Asset.Assets.History")
            .WithSummary("Lifecycle movements of an asset, newest first (latest 500).")
            .Produces<ApiResponse<IReadOnlyList<MovementItem>>>();

        api.MapGet("/asset/assignees", async (string? search, string? userNames, string? departmentCode, bool? atMyLocation, IAssetService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.AssigneesAsync(search, userNames, departmentCode, atMyLocation == true, ct)).ToHttpResult(http, ctx))
            .WithTags("Assets")
            .RequirePermission("Asset.Assets.Read")
            .WithName("Asset.Assignees.Search")
            .WithSummary("Active users an asset can be given to (Transferred to): top 50 matching search, or the given userNames (comma separated). With departmentCode: users of that department plus users with no department. With atMyLocation=true: users at the signed-in user's location plus users with no location.")
            .Produces<ApiResponse<IReadOnlyList<AssigneeItem>>>();

        assets.MapDocumentEndpoints(
            "Asset",
            "Asset",
            "Asset.Assets.Read",
            "Asset.Assets.Manage",
            (ownerId, http, ct) => http.RequestServices.GetRequiredService<IAssetService>().ExistsAsync(ownerId, ct),
            "Assets");
    }

    /// <summary>
    /// POST /asset/assets/bulk/{route}. Each asset is saved on its own: one whose status does not allow the step, or that
    /// fails any other check, is skipped and listed with the reason, and the rest are still saved.
    /// </summary>
    private static void MapBulkMove(RouteGroupBuilder assets, string route, string action, string permission, string summary) =>
        assets.MapPost("/bulk/" + route, async (BulkMoveAssetRequest request, IAssetService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.MoveManyAsync(action, request, ct)).ToHttpResult(http, ctx))
            .Validate<BulkMoveAssetRequest>()
            .RequirePermission(permission)
            .WithName("Asset.Assets.Bulk" + action)
            .WithSummary(summary + " Assets the step does not fit are skipped and reported one by one.")
            .Produces<ApiResponse<BulkMoveResult>>();

    private static void MapMove(RouteGroupBuilder assets, string route, string action, string permission, string summary) =>
        assets.MapPost("/{tag}/" + route, async (string tag, MoveAssetRequest request, IAssetService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.MoveAsync(tag, action, request, ct)).ToHttpResult(http, ctx))
            .Validate<MoveAssetRequest>()
            .RequirePermission(permission)
            .WithName("Asset.Assets." + action)
            .WithSummary(summary)
            .Produces<ApiResponse<AssetDetails>>();
}
