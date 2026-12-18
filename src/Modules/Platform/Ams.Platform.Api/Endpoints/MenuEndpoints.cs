using Ams.Infrastructure.Web;
using Ams.Infrastructure.Web.Security;
using Ams.Infrastructure.Web.Validation;
using Ams.Platform.Application.Menus;
using Ams.Platform.Application.Organization;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Ams.Platform.Api.Endpoints;

internal static class MenuEndpoints
{
    private const string Manage = "System.Menus.Manage";

    public static void MapMenuEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGroup("/platform").WithTags("Menu").MapGet("/menu", async (IMenuService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.MyMenuAsync(ct)).ToHttpResult(http, ctx))
            .RequireAuthorization()
            .WithName("Platform.Menu.Mine")
            .WithSummary("The signed-in user's menu: options of the organisation's products the user has permission for, as a tree.")
            .Produces<ApiResponse<IReadOnlyList<MenuNode>>>();

        var system = api.MapGroup("/system").WithTags("Menus and products (platform operator)");

        system.MapGet("/menus", async (IMenuService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListMenusAsync(ct)).ToHttpResult(http, ctx))
            .RequirePermission(Manage)
            .WithName("System.Menus.List")
            .WithSummary("Every menu option with its parent, permissions and products. SYSTEM organisation only.")
            .Produces<ApiResponse<IReadOnlyList<MenuItem>>>();

        system.MapPut("/menus/{code}", async (string code, SaveMenuRequest request, IMenuService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveMenuAsync(code, request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveMenuRequest>()
            .RequirePermission(Manage)
            .WithName("System.Menus.Save")
            .WithSummary("Create or update a menu option (parent menu, address, icon, order, permissions). Deactivate instead of delete.")
            .Produces<ApiResponse<Saved>>();

        system.MapGet("/products", async (IMenuService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListProductsAsync(ct)).ToHttpResult(http, ctx))
            .RequirePermission(Manage)
            .WithName("System.Products.List")
            .WithSummary("Every product with its menus and the organisations that have it. SYSTEM organisation only.")
            .Produces<ApiResponse<IReadOnlyList<ProductItem>>>();

        system.MapPut("/products/{code}", async (string code, SaveProductRequest request, IMenuService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveProductAsync(code, request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveProductRequest>()
            .RequirePermission(Manage)
            .WithName("System.Products.Save")
            .WithSummary("Create or update a product, its menus and the organisations that have it.")
            .Produces<ApiResponse<Saved>>();
    }
}
