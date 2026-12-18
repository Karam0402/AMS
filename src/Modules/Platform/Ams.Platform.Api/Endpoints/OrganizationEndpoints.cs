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

        // Brands and models appear in every module's screens, so anyone signed in can read them.
        platform.MapGet("/brands", async (bool? includeInactive, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListBrandsAsync(includeInactive ?? false, ct)).ToHttpResult(http, ctx))
            .RequireAuthorization()
            .WithName("Platform.Brands.List")
            .WithSummary("The organisation's brands, with model counts and last change.")
            .Produces<ApiResponse<IReadOnlyList<BrandItem>>>();

        platform.MapPut("/brands/{code}", async (string code, SaveBrandRequest request, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveBrandAsync(code, request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveBrandRequest>()
            .RequirePermission(Manage)
            .WithName("Platform.Brands.Save")
            .WithSummary("Create or update a brand. Deactivate instead of delete.")
            .Produces<ApiResponse<Saved>>();

        // Conditions (New, Good, Damaged ...) are picked on asset and audit screens, so anyone signed in can read them.
        platform.MapGet("/conditions", async (bool? includeInactive, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListConditionsAsync(includeInactive ?? false, ct)).ToHttpResult(http, ctx))
            .RequireAuthorization()
            .WithName("Platform.Conditions.List")
            .WithSummary("The organisation's asset conditions, in display order, with asset counts and last change.")
            .Produces<ApiResponse<IReadOnlyList<ConditionItem>>>();

        platform.MapPut("/conditions/{code}", async (string code, SaveConditionRequest request, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveConditionAsync(code, request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveConditionRequest>()
            .RequirePermission(Manage)
            .WithName("Platform.Conditions.Save")
            .WithSummary("Create or update an asset condition. Deactivate instead of delete.")
            .Produces<ApiResponse<Saved>>();

        platform.MapGet("/models", async (bool? includeInactive, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListModelsAsync(includeInactive ?? false, ct)).ToHttpResult(http, ctx))
            .RequireAuthorization()
            .WithName("Platform.Models.List")
            .WithSummary("The organisation's asset models, with brand, category and last change.")
            .Produces<ApiResponse<IReadOnlyList<ModelItem>>>();

        platform.MapPut("/models/{code}", async (string code, SaveModelRequest request, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveModelAsync(code, request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveModelRequest>()
            .RequirePermission(Manage)
            .WithName("Platform.Models.Save")
            .WithSummary("Create or update an asset model. Deactivate instead of delete.")
            .Produces<ApiResponse<Saved>>();

        // Barcode / label templates. Anyone signed in can read them (to print labels); managing needs Manage.
        platform.MapGet("/label-templates", async (string? source, string? form, bool? includeInactive, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListLabelTemplatesAsync(source, form, includeInactive ?? false, ct)).ToHttpResult(http, ctx))
            .RequireAuthorization()
            .WithName("Platform.LabelTemplates.List")
            .WithSummary("Label templates with their size, page layout and design; optionally of one data source.")
            .Produces<ApiResponse<IReadOnlyList<LabelTemplateItem>>>();

        platform.MapPut("/label-templates/{code}", async (string code, SaveLabelTemplateRequest request, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveLabelTemplateAsync(code, request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveLabelTemplateRequest>()
            .RequirePermission(Manage)
            .WithName("Platform.LabelTemplates.Save")
            .WithSummary("Create or update a label template. Deactivate instead of delete.")
            .Produces<ApiResponse<Saved>>();

        // Tax settings: tax groups and the tax rates in each group. Anyone signed in can read them.
        platform.MapGet("/tax-groups", async (bool? includeInactive, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListTaxGroupsAsync(includeInactive ?? false, ct)).ToHttpResult(http, ctx))
            .RequireAuthorization()
            .WithName("Platform.TaxGroups.List")
            .WithSummary("The organisation's tax groups, with rate counts and last change.")
            .Produces<ApiResponse<IReadOnlyList<TaxGroupItem>>>();

        platform.MapPut("/tax-groups/{code}", async (string code, SaveTaxGroupRequest request, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveTaxGroupAsync(code, request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveTaxGroupRequest>()
            .RequirePermission(Manage)
            .WithName("Platform.TaxGroups.Save")
            .WithSummary("Create or update a tax group. Deactivate instead of delete.")
            .Produces<ApiResponse<Saved>>();

        platform.MapGet("/tax-rates", async (bool? includeInactive, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListTaxRatesAsync(includeInactive ?? false, ct)).ToHttpResult(http, ctx))
            .RequireAuthorization()
            .WithName("Platform.TaxRates.List")
            .WithSummary("The organisation's tax rates, with their group and last change.")
            .Produces<ApiResponse<IReadOnlyList<TaxRateItem>>>();

        platform.MapPut("/tax-rates/{code}", async (string code, SaveTaxRateRequest request, IOrganizationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveTaxRateAsync(code, request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveTaxRateRequest>()
            .RequirePermission(Manage)
            .WithName("Platform.TaxRates.Save")
            .WithSummary("Create or update a tax rate. Deactivate instead of delete.")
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
