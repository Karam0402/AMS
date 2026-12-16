using Ams.Infrastructure.Web;
using Ams.Infrastructure.Web.Documents;
using Ams.Infrastructure.Web.Security;
using Ams.Infrastructure.Web.Validation;
using Ams.Maintenance.Application.Abstractions;
using Ams.Maintenance.Application.Plans;
using Ams.Maintenance.Application.WorkOrders;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using P = Ams.Maintenance.Application.Abstractions.MaintenancePermissions;

namespace Ams.Maintenance.Api.Endpoints;

internal static class MaintenanceEndpoints
{
    public static void MapMaintenanceEndpoints(this IEndpointRouteBuilder api)
    {
        var plans = api.MapGroup("/maintenance/plans").WithTags("Maintenance plans");

        plans.MapGet("/", async (string? search, string? assetTag, bool? includeInactive, int? page, int? pageSize, IPlanService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListAsync(search, assetTag, includeInactive ?? false, page ?? 1, pageSize ?? 25, ct)).ToHttpResult(http, ctx))
            .RequirePermission(P.Read)
            .WithName("Maintenance.Plans.List")
            .WithSummary("Preventive maintenance plans, soonest due first.")
            .Produces<ApiResponse<PagedList<PlanListItem>>>();

        plans.MapGet("/{code}", async (string code, IPlanService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.GetAsync(code, ct)).ToHttpResult(http, ctx))
            .RequirePermission(P.Read)
            .WithName("Maintenance.Plans.Get")
            .WithSummary("A plan with its checklist and next five due dates.")
            .Produces<ApiResponse<PlanDetails>>();

        plans.MapPut("/{code}", async (string code, SavePlanRequest request, IPlanService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveAsync(code, request, ct)).ToHttpResult(http, ctx))
            .Validate<SavePlanRequest>()
            .RequirePermission(P.ManagePlans)
            .WithName("Maintenance.Plans.Save")
            .WithSummary("Create or change a plan. Changing the start date, frequency or interval restarts the schedule from today.")
            .Produces<ApiResponse<PlanSaved>>();

        plans.MapPost("/{code}/generate", async (string code, IPlanService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.GenerateNowAsync(code, ct)).ToHttpResult(http, ctx))
            .RequirePermission(P.ManageWorkOrders)
            .WithName("Maintenance.Plans.Generate")
            .WithSummary("Create the plan's next work order now instead of waiting for its lead time.")
            .Produces<ApiResponse<WorkOrdersGenerated>>();

        var orders = api.MapGroup("/maintenance/work-orders").WithTags("Work orders");

        orders.MapGet("/", async (string? search, string? status, string? workType, string? assetTag, bool? assignedToMe, bool? overdue, int? dueWithinDays, int? page, int? pageSize,
                    IWorkOrderService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SearchAsync(new WorkOrderSearch(search, status, workType, assetTag, assignedToMe ?? false, overdue ?? false, dueWithinDays), page ?? 1, pageSize ?? 25, ct)).ToHttpResult(http, ctx))
            .RequirePermission(P.Read)
            .WithName("Maintenance.WorkOrders.Search")
            .WithSummary("Work orders. status: Active (open, in progress or on hold), Open, InProgress, OnHold, Completed, Cancelled. overdue and assignedToMe narrow the list.")
            .Produces<ApiResponse<PagedList<WorkOrderListItem>>>();

        orders.MapPost("/", async (CreateWorkOrderRequest request, IWorkOrderService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.CreateAsync(request, ct)).ToHttpResult(http, ctx))
            .Validate<CreateWorkOrderRequest>()
            .RequirePermission(P.ManageWorkOrders)
            .WithName("Maintenance.WorkOrders.Create")
            .WithSummary("Create a corrective work order for an asset or from a ticket.")
            .Produces<ApiResponse<WorkOrderDetails>>();

        orders.MapGet("/{no}", async (string no, IWorkOrderService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.GetAsync(no, ct)).ToHttpResult(http, ctx))
            .RequirePermission(P.Read)
            .WithName("Maintenance.WorkOrders.Get")
            .WithSummary("A work order with its checklist and the steps you may take now.")
            .Produces<ApiResponse<WorkOrderDetails>>();

        orders.MapPost("/{no}/{action:regex(^(save|assign|start|hold|complete|cancel)$)}", async (string no, string action, WorkOrderStepRequest request, IWorkOrderService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ActAsync(no, action, request, ct)).ToHttpResult(http, ctx))
            .Validate<WorkOrderStepRequest>()
            .RequireAnyPermission(P.ManageWorkOrders, P.Execute)
            .WithName("Maintenance.WorkOrders.Step")
            .WithSummary("save, start, hold or complete (technicians on their own work orders), assign or cancel (managers). Complete needs every checklist item ticked.")
            .Produces<ApiResponse<WorkOrderDetails>>();

        orders.MapDocumentEndpoints(
            "Maintenance",
            "WorkOrder",
            P.Read,
            P.ManageWorkOrders + "|" + P.Execute,
            (ownerId, http, ct) => http.RequestServices.GetRequiredService<IWorkOrderService>().ExistsAsync(ownerId, ct),
            "Work orders");

        api.MapGet("/maintenance/dashboard", async (IWorkOrderService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.DashboardAsync(ct)).ToHttpResult(http, ctx))
            .RequirePermission(P.Read)
            .WithTags("Work orders")
            .WithName("Maintenance.Dashboard")
            .WithSummary("Work order counts, overdue and due soon, this month's cost and downtime, preventive compliance and 12 months of cost.")
            .Produces<ApiResponse<MaintenanceDashboard>>();

        api.MapGet("/maintenance/assets/{tag}/summary", async (string tag, IWorkOrderService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.AssetSummaryAsync(tag, ct)).ToHttpResult(http, ctx))
            .RequirePermission("Asset.Assets.Read")
            .WithTags("Work orders")
            .WithName("Maintenance.AssetSummary")
            .WithSummary("Tickets, work orders, downtime and maintenance cost of one asset.")
            .Produces<ApiResponse<AssetMaintenanceSummary>>();
    }
}
