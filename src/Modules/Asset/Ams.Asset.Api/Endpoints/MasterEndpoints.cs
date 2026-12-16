using Ams.Asset.Application.Abstractions;
using Ams.Asset.Application.Masters;
using Ams.Infrastructure.Web;
using Ams.Infrastructure.Web.Security;
using Ams.Infrastructure.Web.Validation;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Ams.Asset.Api.Endpoints;

internal static class MasterEndpoints
{
    public static void MapAssetMasterEndpoints(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/asset").WithTags("Asset masters");

        group.MapGet("/categories", async (bool? includeInactive, IAssetMasterService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListCategoriesAsync(includeInactive ?? false, ct)).ToHttpResult(http, ctx))
            .RequirePermission("Asset.Assets.Read")
            .WithName("Asset.Categories.List")
            .WithSummary("Asset categories as a flat list ordered for a tree (up to five levels).")
            .Produces<ApiResponse<IReadOnlyList<CategoryItem>>>();

        group.MapPut("/categories/{code}", async (string code, SaveCategoryRequest request, IAssetMasterService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveCategoryAsync(code, request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveCategoryRequest>()
            .RequirePermission("Asset.Masters.Manage")
            .WithName("Asset.Categories.Save")
            .WithSummary("Create or change a category. Send the row version when changing one.")
            .Produces<ApiResponse<MasterSaved>>();

        group.MapGet("/types", async (bool? includeInactive, IAssetMasterService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListTypesAsync(includeInactive ?? false, ct)).ToHttpResult(http, ctx))
            .RequirePermission("Asset.Assets.Read")
            .WithName("Asset.Types.List")
            .WithSummary("Asset types with their category and the form that holds their custom fields.")
            .Produces<ApiResponse<IReadOnlyList<AssetTypeItem>>>();

        group.MapPut("/types/{code}", async (string code, SaveAssetTypeRequest request, IAssetMasterService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveTypeAsync(code, request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveAssetTypeRequest>()
            .RequirePermission("Asset.Masters.Manage")
            .WithName("Asset.Types.Save")
            .WithSummary("Create or change an asset type.")
            .Produces<ApiResponse<MasterSaved>>();

        group.MapGet("/vendors", async (string? search, bool? includeInactive, int? page, int? pageSize, IAssetMasterService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListVendorsAsync(search, includeInactive ?? false, page ?? 1, pageSize ?? 50, ct)).ToHttpResult(http, ctx))
            .RequirePermission("Asset.Assets.Read")
            .WithName("Asset.Vendors.List")
            .WithSummary("Vendors, searchable by code, name or tax number.")
            .Produces<ApiResponse<PagedList<VendorItem>>>();

        group.MapPut("/vendors/{code}", async (string code, SaveVendorRequest request, IAssetMasterService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveVendorAsync(code, request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveVendorRequest>()
            .RequirePermission("Asset.Masters.Manage")
            .WithName("Asset.Vendors.Save")
            .WithSummary("Create or change a vendor.")
            .Produces<ApiResponse<MasterSaved>>();
    }
}
