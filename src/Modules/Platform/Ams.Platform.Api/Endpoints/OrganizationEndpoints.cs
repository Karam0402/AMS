using Ams.Infrastructure.Web;
using Ams.Infrastructure.Web.Security;
using Ams.Infrastructure.Web.Validation;
using Ams.Platform.Application.Abstractions;
using Ams.Platform.Application.Organization;
using Ams.Platform.Application.Tenants;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Ams.Platform.Api.Endpoints;

internal static class OrganizationEndpoints
{
    private const string Read = "Platform.Organization.Read";
    private const string Manage = "Platform.Organization.Manage";

    public static void MapOrganizationEndpoints(this IEndpointRouteBuilder api)
    {
        var platform = api.MapGroup("/platform").WithTags("Organisation");

        platform.MapGet("/organizations", async (bool? includeInactive, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListOrganizationsAsync(includeInactive ?? false, ct)).ToHttpResult(http, ctx))
            .RequirePermission(Read)
            .WithName("Platform.Organizations.List")
            .WithSummary("Organisations (companies, branches or legal entities).")
            .Produces<ApiResponse<IReadOnlyList<OrganizationItem>>>();

        platform.MapPut("/organizations/{code}", async (string code, SaveOrganizationRequest request, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveOrganizationAsync(code, request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveOrganizationRequest>()
            .RequirePermission(Manage)
            .WithName("Platform.Organizations.Save")
            .WithSummary("Create or update an organisation. Deactivate instead of delete.")
            .Produces<ApiResponse<Saved>>();

        platform.MapGet("/status-types", async (IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListStatusTypesAsync(ct)).ToHttpResult(http, ctx))
            .RequireAuthorization()
            .WithName("Platform.StatusTypes.List")
            .WithSummary("The fixed status types (Allotted, Unallotted, Discarded). They cannot be added or changed.")
            .Produces<ApiResponse<IReadOnlyList<StatusTypeItem>>>();

        // Every module's screens show statuses, so anyone signed in can read them.
        platform.MapGet("/statuses", async (bool? includeInactive, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListStatusesAsync(includeInactive ?? false, ct)).ToHttpResult(http, ctx))
            .RequireAuthorization()
            .WithName("Platform.Statuses.List")
            .WithSummary("The organisation's statuses, each of one status type, with the categories it is limited to.")
            .Produces<ApiResponse<IReadOnlyList<StatusItem>>>();

        platform.MapPut("/statuses/{code}", async (string code, SaveStatusRequest request, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveStatusAsync(code, request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveStatusRequest>()
            .RequirePermission(Manage)
            .WithName("Platform.Statuses.Save")
            .WithSummary("Create or update a status. Deactivate instead of delete.")
            .Produces<ApiResponse<Saved>>();

        // Branches and models appear in every module's screens, so anyone signed in can read them.
        platform.MapGet("/branches", async (bool? includeInactive, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListBranchesAsync(includeInactive ?? false, ct)).ToHttpResult(http, ctx))
            .RequireAuthorization()
            .WithName("Platform.Branches.List")
            .WithSummary("The organisation's branches, with company, location and last change.")
            .Produces<ApiResponse<IReadOnlyList<BranchItem>>>();

        platform.MapPut("/branches/{code}", async (string code, SaveBranchRequest request, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveBranchAsync(code, request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveBranchRequest>()
            .RequirePermission(Manage)
            .WithName("Platform.Branches.Save")
            .WithSummary("Create or update a branch. Deactivate instead of delete.")
            .Produces<ApiResponse<Saved>>();

        platform.MapGet("/models", async (bool? includeInactive, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListModelsAsync(includeInactive ?? false, ct)).ToHttpResult(http, ctx))
            .RequireAuthorization()
            .WithName("Platform.Models.List")
            .WithSummary("The organisation's asset models (make and model number), with category and last change.")
            .Produces<ApiResponse<IReadOnlyList<ModelItem>>>();

        platform.MapPut("/models/{code}", async (string code, SaveModelRequest request, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveModelAsync(code, request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveModelRequest>()
            .RequirePermission(Manage)
            .WithName("Platform.Models.Save")
            .WithSummary("Create or update an asset model. Deactivate instead of delete.")
            .Produces<ApiResponse<Saved>>();

        MapTree(platform, "departments", TreeMaster.Department);
        MapTree(platform, "locations", TreeMaster.Location);

        platform.MapGet("/master-forms", async (IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListMasterFormsAsync(ct)).ToHttpResult(http, ctx))
            .RequirePermission(Read)
            .WithName("Platform.MasterForms.List")
            .WithSummary("Which Form Builder form supplies each master's extra fields.")
            .Produces<ApiResponse<IReadOnlyList<MasterFormLink>>>();

        platform.MapPut("/master-forms/{masterType}", async (string masterType, SaveMasterFormRequest request, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveMasterFormAsync(masterType, request, ct)).ToHttpResult(http, ctx))
            .RequirePermission(Manage)
            .WithName("Platform.MasterForms.Save")
            .WithSummary("Link a published form to Organization, Department or Location for extra fields (formCode null removes it).");

        var system = api.MapGroup("/system/tenants").WithTags("Tenants (platform operator)");

        system.MapGet("", async (ITenantAdminService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListAsync(ct)).ToHttpResult(http, ctx))
            .RequirePermission("System.Tenants.Manage")
            .WithName("System.Tenants.List")
            .WithSummary("All customer organisations with user and record counts. SYSTEM organisation only.")
            .Produces<ApiResponse<IReadOnlyList<TenantSummary>>>();

        system.MapPost("", async (CreateTenantRequest request, ITenantAdminService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.CreateAsync(request, ct)).ToHttpResult(http, ctx))
            .Validate<CreateTenantRequest>()
            .RequirePermission("System.Tenants.Manage")
            .WithName("System.Tenants.Create")
            .WithSummary("Create a customer organisation and its first administrator (temporary password, valid 72 hours).")
            .Produces<ApiResponse<TenantCreated>>();

        system.MapPost("/{code}/suspend", async (string code, ITenantAdminService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SetStatusAsync(code, active: false, ct)).ToHttpResult(http, ctx))
            .RequirePermission("System.Tenants.Manage")
            .WithName("System.Tenants.Suspend")
            .WithSummary("Suspend a customer organisation: no sign-in, sessions stop refreshing, no permissions.");

        system.MapPost("/{code}/reactivate", async (string code, ITenantAdminService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SetStatusAsync(code, active: true, ct)).ToHttpResult(http, ctx))
            .RequirePermission("System.Tenants.Manage")
            .WithName("System.Tenants.Reactivate")
            .WithSummary("Reactivate a suspended customer organisation.");
    }

    private static void MapTree(RouteGroupBuilder platform, string route, TreeMaster master)
    {
        var name = master.ToString();
        var group = platform.MapGroup("/" + route);

        group.MapGet("", async (string? parent, bool? includeInactive, int? page, int? pageSize, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ChildrenAsync(master, parent, includeInactive ?? false, page ?? 1, pageSize ?? 100, ct)).ToHttpResult(http, ctx, list => list.PageInfo))
            .RequirePermission(Read)
            .WithName($"Platform.{name}s.Children")
            .WithSummary($"One level of the {route} tree: children of ?parent=, or the top level. Paged (up to 500).")
            .Produces<ApiResponse<PagedList<TreeNode>>>();

        group.MapGet("/table", async (string? q, bool? includeInactive, int? page, int? pageSize, string? sort, bool? desc, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.TableAsync(master, q, includeInactive ?? false, page ?? 1, pageSize ?? 50, sort, desc ?? false, ct)).ToHttpResult(http, ctx, list => list.PageInfo))
            .RequirePermission(Read)
            .WithName($"Platform.{name}s.Table")
            .WithSummary($"All {route} as a flat table (code or name starting with ?q=), with parent and last change. Sorted by ?sort=code|name|parent|type|active|changed and ?desc=true. Paged.")
            .Produces<ApiResponse<PagedList<TreeTableRow>>>();

        group.MapGet("/search", async (string? q, bool? includeInactive, int? top, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SearchAsync(master, q, includeInactive ?? false, top ?? 50, ct)).ToHttpResult(http, ctx))
            .RequirePermission(Read)
            .WithName($"Platform.{name}s.Search")
            .WithSummary($"Find {route} whose code or name starts with ?q=, with the path to each.")
            .Produces<ApiResponse<IReadOnlyList<TreeNode>>>();

        group.MapGet("/{code}", async (string code, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.GetAsync(master, code, ct)).ToHttpResult(http, ctx))
            .RequirePermission(Read)
            .WithName($"Platform.{name}s.Get")
            .Produces<ApiResponse<TreeNodeDetails>>();

        group.MapPut("/{code}", async (string code, SaveTreeNodeRequest request, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveAsync(master, code, request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveTreeNodeRequest>()
            .RequirePermission(Manage)
            .WithName($"Platform.{name}s.Save")
            .WithSummary("Create or update; moving changes the parent. Deactivate instead of delete.")
            .Produces<ApiResponse<TreeNodeDetails>>();

        group.MapPost("/import", async (bool? validateOnly, ImportRequest request, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ImportAsync(master, request, validateOnly ?? true, ct)).ToHttpResult(http, ctx))
            .Validate<ImportRequest>()
            .RequirePermission(Manage)
            .WithName($"Platform.{name}s.Import")
            .WithSummary("Import up to 5,000 rows. ?validateOnly=true (default) previews the problems; false saves, all or nothing.")
            .Produces<ApiResponse<ImportResult>>();
    }
}
