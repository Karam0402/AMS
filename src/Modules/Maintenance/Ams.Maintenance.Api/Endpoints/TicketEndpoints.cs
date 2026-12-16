using Ams.Infrastructure.Web;
using Ams.Infrastructure.Web.Documents;
using Ams.Infrastructure.Web.Security;
using Ams.Infrastructure.Web.Validation;
using Ams.Maintenance.Application.Abstractions;
using Ams.Maintenance.Application.Tickets;
using Ams.Maintenance.Application.WorkOrders;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using P = Ams.Maintenance.Application.Abstractions.MaintenancePermissions;

namespace Ams.Maintenance.Api.Endpoints;

internal static class TicketEndpoints
{
    public static void MapTicketEndpoints(this IEndpointRouteBuilder api)
    {
        var tickets = api.MapGroup("/tickets").WithTags("Tickets");

        tickets.MapGet("/", async (string? search, string? status, string? priority, string? categoryCode, string? assignedTo, bool? assignedToMe, bool? unassigned,
                    string? assetTag, bool? breached, bool? escalated, int? page, int? pageSize, ITicketService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SearchAsync(new TicketSearch(search, status, priority, categoryCode, assignedTo, assignedToMe ?? false, unassigned ?? false, assetTag, breached ?? false, escalated ?? false),
                    page ?? 1, pageSize ?? 25, ct)).ToHttpResult(http, ctx))
            .RequireAnyPermission(P.RaiseTickets, P.ReadTickets, P.WorkTickets)
            .WithName("Tickets.Search")
            .WithSummary("Tickets, open and most urgent first. People who can only raise tickets see their own. status: Open (not resolved or closed) or a status.")
            .Produces<ApiResponse<PagedList<TicketListItem>>>();

        tickets.MapPost("/", async (RaiseTicketRequest request, ITicketService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.RaiseAsync(request, ct)).ToHttpResult(http, ctx))
            .Validate<RaiseTicketRequest>()
            .RequireAnyPermission(P.RaiseTickets, P.WorkTickets)
            .WithName("Tickets.Raise")
            .WithSummary("Raise a ticket. Priority defaults to the category's; the SLA clock starts now.")
            .Produces<ApiResponse<TicketDetails>>();

        tickets.MapGet("/dashboard", async (ITicketService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.DashboardAsync(ct)).ToHttpResult(http, ctx))
            .RequireAnyPermission(P.ReadTickets, P.WorkTickets)
            .WithName("Tickets.Dashboard")
            .WithSummary("Open tickets by status and priority, SLA breaches, escalations, 30-day resolution figures and a 14-day trend.")
            .Produces<ApiResponse<TicketDashboard>>();

        tickets.MapGet("/categories", async (bool? includeInactive, ITicketService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListCategoriesAsync(includeInactive ?? false, ct)).ToHttpResult(http, ctx))
            .RequireAnyPermission(P.RaiseTickets, P.ReadTickets, P.WorkTickets, P.TicketSettings)
            .WithName("Tickets.Categories.List")
            .WithSummary("Ticket categories.")
            .Produces<ApiResponse<IReadOnlyList<TicketCategoryItem>>>();

        tickets.MapPut("/categories/{code}", async (string code, SaveTicketCategoryRequest request, ITicketService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveCategoryAsync(code, request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveTicketCategoryRequest>()
            .RequirePermission(P.TicketSettings)
            .WithName("Tickets.Categories.Save")
            .WithSummary("Create or change a category with its default priority, default assignee and escalation contact.")
            .Produces<ApiResponse<CategorySaved>>();

        tickets.MapGet("/settings", async (ITicketService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.GetSettingsAsync(ct)).ToHttpResult(http, ctx))
            .RequireAnyPermission(P.ReadTickets, P.WorkTickets, P.TicketSettings)
            .WithName("Tickets.Settings.Get")
            .WithSummary("SLA targets per priority and the workflow in force.")
            .Produces<ApiResponse<TicketSettings>>();

        tickets.MapPut("/settings", async (SaveTicketSettingsRequest request, ITicketService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveSettingsAsync(request, ct)).ToHttpResult(http, ctx))
            .RequirePermission(P.TicketSettings)
            .WithName("Tickets.Settings.Save")
            .WithSummary("Save SLA targets and/or the workflow. Leave a part out to keep it; an empty workflow restores the built-in one.")
            .Produces<ApiResponse<TicketSettings>>();

        tickets.MapGet("/{no}", async (string no, ITicketService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.GetAsync(no, ct)).ToHttpResult(http, ctx))
            .RequireAnyPermission(P.RaiseTickets, P.ReadTickets, P.WorkTickets)
            .WithName("Tickets.Get")
            .WithSummary("A ticket with its SLA state and the statuses you may move it to.")
            .Produces<ApiResponse<TicketDetails>>();

        tickets.MapPut("/{no}", async (string no, UpdateTicketRequest request, ITicketService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.UpdateAsync(no, request, ct)).ToHttpResult(http, ctx))
            .Validate<UpdateTicketRequest>()
            .RequirePermission(P.WorkTickets)
            .WithName("Tickets.Update")
            .WithSummary("Change a ticket's details. A new priority recalculates the SLA targets.")
            .Produces<ApiResponse<TicketDetails>>();

        tickets.MapPost("/{no}/assign", async (string no, AssignTicketRequest request, ITicketService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.AssignAsync(no, request, ct)).ToHttpResult(http, ctx))
            .RequirePermission(P.WorkTickets)
            .WithName("Tickets.Assign")
            .WithSummary("Assign a ticket. A new ticket becomes Assigned.")
            .Produces<ApiResponse<TicketDetails>>();

        tickets.MapPost("/{no}/status", async (string no, ChangeTicketStatusRequest request, ITicketService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ChangeStatusAsync(no, request, ct)).ToHttpResult(http, ctx))
            .Validate<ChangeTicketStatusRequest>()
            .RequireAnyPermission(P.RaiseTickets, P.WorkTickets)
            .WithName("Tickets.ChangeStatus")
            .WithSummary("Move a ticket along the workflow. Reporters may close or reopen their own resolved tickets.")
            .Produces<ApiResponse<TicketDetails>>();

        tickets.MapPost("/{no}/escalate", async (string no, EscalateTicketRequest request, ITicketService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.EscalateAsync(no, request, ct)).ToHttpResult(http, ctx))
            .RequirePermission(P.WorkTickets)
            .WithName("Tickets.Escalate")
            .WithSummary("Raise the escalation level by one (up to 3).")
            .Produces<ApiResponse<TicketDetails>>();

        tickets.MapGet("/{no}/activity", async (string no, ITicketService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ActivityAsync(no, ct)).ToHttpResult(http, ctx))
            .RequireAnyPermission(P.RaiseTickets, P.ReadTickets, P.WorkTickets)
            .WithName("Tickets.Activity")
            .WithSummary("Comments and history of a ticket. Internal notes only for agents.")
            .Produces<ApiResponse<TicketActivity>>();

        tickets.MapPost("/{no}/comments", async (string no, AddCommentRequest request, ITicketService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.CommentAsync(no, request, ct)).ToHttpResult(http, ctx))
            .Validate<AddCommentRequest>()
            .RequireAnyPermission(P.RaiseTickets, P.ReadTickets, P.WorkTickets)
            .WithName("Tickets.Comment")
            .WithSummary("Add a comment, or an internal note (agents).")
            .Produces<ApiResponse<TicketActivity>>();

        tickets.MapPost("/{no}/work-order", async (string no, CreateWorkOrderRequest request, IWorkOrderService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.CreateAsync(request with { TicketNo = no }, ct)).ToHttpResult(http, ctx))
            .RequirePermission(P.ManageWorkOrders)
            .WithName("Tickets.CreateWorkOrder")
            .WithSummary("Create a corrective work order from a ticket (uses the ticket's asset unless another is given).")
            .Produces<ApiResponse<WorkOrderDetails>>();

        tickets.MapDocumentEndpoints(
            "Ticket",
            "Ticket",
            P.RaiseTickets + "|" + P.ReadTickets + "|" + P.WorkTickets,
            P.RaiseTickets + "|" + P.WorkTickets,
            (ownerId, http, ct) => http.RequestServices.GetRequiredService<ITicketService>().VisibleAsync(ownerId, ct),
            "Tickets");
    }
}
