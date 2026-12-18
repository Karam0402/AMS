using Ams.Infrastructure.Web;
using Ams.Infrastructure.Web.Security;
using Ams.Infrastructure.Web.Validation;
using Ams.Platform.Application.Abstractions;
using Ams.Platform.Application.Roles;
using Ams.Platform.Application.Settings;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Ams.Platform.Api.Endpoints;

internal static class RoleEndpoints
{
    public static void MapRoleEndpoints(this IEndpointRouteBuilder api)
    {
        var platform = api.MapGroup("/platform");
        var roles = platform.MapGroup("/roles").WithTags("Roles");

        roles.MapGet("", async (IRoleService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListAsync(ct)).ToHttpResult(http, ctx))
            .RequirePermission("Platform.Roles.Read")
            .WithName("Platform.Roles.List")
            .WithSummary("Roles with user and permission counts.")
            .Produces<ApiResponse<IReadOnlyList<RoleListItem>>>();

        roles.MapGet("/{code}", async (string code, IRoleService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.GetAsync(code, ct)).ToHttpResult(http, ctx))
            .RequirePermission("Platform.Roles.Read")
            .WithName("Platform.Roles.Get")
            .WithSummary("A role with its permissions and users.")
            .Produces<ApiResponse<RoleDetails>>();

        roles.MapPut("/{code}", async (string code, SaveRoleRequest request, IRoleService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveAsync(code, request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveRoleRequest>()
            .RequirePermission("Platform.Roles.Manage")
            .WithName("Platform.Roles.Save")
            .WithSummary("Create or update a role and replace its permissions. The Administrator role cannot be edited.")
            .Produces<ApiResponse<RoleDetails>>();

        roles.MapDelete("/{code}", async (string code, string? rowVersion, IRoleService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.DeleteAsync(code, rowVersion, ct)).ToHttpResult(http, ctx))
            .RequirePermission("Platform.Roles.Manage")
            .WithName("Platform.Roles.Delete")
            .WithSummary("Delete a role nobody holds. System roles cannot be deleted.");

        platform.MapGet("/permissions", async (IRoleService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListPermissionsAsync(ct)).ToHttpResult(http, ctx))
            .WithTags("Roles")
            .RequirePermission("Platform.Roles.Read")
            .WithName("Platform.Permissions.List")
            .WithSummary("Permissions that can be given to roles in your organisation.")
            .Produces<ApiResponse<IReadOnlyList<PermissionInfo>>>();

        platform.MapGet("/product-levels", async (IRoleService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListProductLevelsAsync(ct)).ToHttpResult(http, ctx))
            .WithTags("Roles")
            .RequirePermission("Platform.Roles.Read")
            .WithName("Platform.ProductLevels.List")
            .WithSummary("The organisation's products with the permissions each access level (1 View, 2 Use, 3 Manage, 4 Full) gives.")
            .Produces<ApiResponse<IReadOnlyList<ProductLevels>>>();

        platform.MapGet("/users/{userId:guid}/access", async (Guid userId, IRoleService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.GetEffectiveAccessAsync(userId, ct)).ToHttpResult(http, ctx))
            .WithTags("Users")
            .RequirePermission("Platform.Users.Read")
            .WithName("Platform.Users.EffectiveAccess")
            .WithSummary("A user's access once their roles are combined: for each product the highest level any role gives.")
            .Produces<ApiResponse<EffectiveAccess>>();

        var settings = platform.MapGroup("/settings").WithTags("Settings");

        settings.MapGet("", async (ITenantSettingsService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.GetAsync(ct)).ToHttpResult(http, ctx))
            .RequirePermission("Platform.Tenant.Manage")
            .WithName("Platform.Settings.Get")
            .WithSummary("Organisation settings: regional formats, password and lockout rules, log retention.")
            .Produces<ApiResponse<TenantSettings>>();

        settings.MapPut("", async (SaveTenantSettingsRequest request, ITenantSettingsService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveAsync(request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveTenantSettingsRequest>()
            .RequirePermission("Platform.Tenant.Manage")
            .WithName("Platform.Settings.Save")
            .WithSummary("Save organisation settings. Security limits cannot go below the product minimums.")
            .Produces<ApiResponse<TenantSettings>>();

        // The company logo: anyone signed in reads it (top bar, labels); only settings managers change it.
        settings.MapGet("/logo", async (ICompanyLogoService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.GetAsync(ct)).ToHttpResult(http, ctx))
            .RequireAuthorization()
            .WithName("Platform.Settings.Logo.Get")
            .WithSummary("The organisation's company logo as a data URL; dataUrl is null when none is set.")
            .Produces<ApiResponse<CompanyLogo>>();

        settings.MapPut("/logo", async (SaveCompanyLogoRequest request, ICompanyLogoService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveAsync(request, ct)).ToHttpResult(http, ctx))
            .RequirePermission("Platform.Tenant.Manage")
            .WithName("Platform.Settings.Logo.Save")
            .WithSummary("Set the company logo: PNG, JPG or SVG up to 512 KB, sent as base64 in content.")
            .Produces<ApiResponse<CompanyLogo>>();

        settings.MapDelete("/logo", async (ICompanyLogoService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.DeleteAsync(ct)).ToHttpResult(http, ctx))
            .RequirePermission("Platform.Tenant.Manage")
            .WithName("Platform.Settings.Logo.Delete")
            .WithSummary("Remove the company logo.")
            .Produces<ApiResponse<CompanyLogo>>();
    }
}
