using System.Text.Json;
using Ams.Maintenance.Application.Abstractions;
using Ams.Maintenance.Domain;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Results;
using FluentValidation;

namespace Ams.Maintenance.Application.WorkOrders;

/// <summary>A corrective work order. Give an asset tag, a ticket number, or both (the ticket's asset is used when the tag is empty).</summary>
public sealed record CreateWorkOrderRequest(string? AssetTag, string? TicketNo, string Title, string? Description, string? Priority, DateOnly? DueDate, string? AssignedUserName);

public sealed record ChecklistResult(bool Done, string? Note);

/// <summary>
/// The body of a work order step. Save, Hold and Complete store the costs, downtime and checklist results as sent, so send
/// the full set each time. Assign uses assignedUserName (empty clears it) and dueDate.
/// </summary>
public sealed record WorkOrderStepRequest(
    string? AssignedUserName,
    DateOnly? DueDate,
    IReadOnlyList<ChecklistResult>? Checklist,
    decimal? LaborCost,
    decimal? PartsCost,
    decimal? OtherCost,
    int? DowntimeMinutes,
    string? CompletionNotes,
    string? RowVersion);

public sealed record WorkOrderCreated(string WorkOrderNo);

public sealed class CreateWorkOrderRequestValidator : AbstractValidator<CreateWorkOrderRequest>
{
    public CreateWorkOrderRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200).WithName("title").WithErrorCode("INVALID_TITLE");
        RuleFor(x => x.Description).MaximumLength(2000).WithName("description");
        RuleFor(x => x.Priority).Must(p => p is null || Priorities.All.Contains(p)).WithName("priority").WithErrorCode("INVALID_PRIORITY");
        RuleFor(x => x).Must(x => !string.IsNullOrWhiteSpace(x.AssetTag) || !string.IsNullOrWhiteSpace(x.TicketNo))
            .WithName("assetTag").WithMessage("Choose the asset to work on.").WithErrorCode("ASSET_REQUIRED");
    }
}

public sealed class WorkOrderStepRequestValidator : AbstractValidator<WorkOrderStepRequest>
{
    public WorkOrderStepRequestValidator()
    {
        RuleFor(x => x.LaborCost).GreaterThanOrEqualTo(0).When(x => x.LaborCost.HasValue).WithName("laborCost").WithErrorCode("NEGATIVE_VALUE");
        RuleFor(x => x.PartsCost).GreaterThanOrEqualTo(0).When(x => x.PartsCost.HasValue).WithName("partsCost").WithErrorCode("NEGATIVE_VALUE");
        RuleFor(x => x.OtherCost).GreaterThanOrEqualTo(0).When(x => x.OtherCost.HasValue).WithName("otherCost").WithErrorCode("NEGATIVE_VALUE");
        RuleFor(x => x.DowntimeMinutes).GreaterThanOrEqualTo(0).When(x => x.DowntimeMinutes.HasValue).WithName("downtimeMinutes").WithErrorCode("NEGATIVE_VALUE");
        RuleFor(x => x.CompletionNotes).MaximumLength(2000).WithName("completionNotes");
        RuleFor(x => x.Checklist).Must(c => c is null || c.Count <= 100).WithName("checklist").WithErrorCode("CHECKLIST_TOO_LONG");
        RuleForEach(x => x.Checklist).Must(i => (i.Note?.Length ?? 0) <= 500).WithName("checklist").WithMessage("Checklist notes can be up to 500 characters.");
    }
}

public interface IWorkOrderService
{
    Task<Result<PagedList<WorkOrderListItem>>> SearchAsync(WorkOrderSearch search, int page, int pageSize, CancellationToken cancellationToken);

    Task<Result<WorkOrderDetails>> GetAsync(string workOrderNo, CancellationToken cancellationToken);

    Task<bool> ExistsAsync(string workOrderNo, CancellationToken cancellationToken);

    Task<Result<WorkOrderDetails>> CreateAsync(CreateWorkOrderRequest request, CancellationToken cancellationToken);

    Task<Result<WorkOrderDetails>> ActAsync(string workOrderNo, string action, WorkOrderStepRequest request, CancellationToken cancellationToken);

    Task<Result<MaintenanceDashboard>> DashboardAsync(CancellationToken cancellationToken);

    Task<Result<AssetMaintenanceSummary>> AssetSummaryAsync(string assetTag, CancellationToken cancellationToken);
}

public sealed class WorkOrderService(IWorkOrderRepository repository, ICallerAccess access, Ams.SharedKernel.Context.IRequestContext context) : IWorkOrderService
{
    private static readonly Error NotFound = Error.NotFound("WORK_ORDER_NOT_FOUND", "The work order does not exist.");

    public async Task<Result<PagedList<WorkOrderListItem>>> SearchAsync(WorkOrderSearch search, int page, int pageSize, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        if (search.Status is not null && search.Status != "Active" && !WorkOrderRules.Statuses.Contains(search.Status))
        {
            return Error.Validation("INVALID_STATUS", "Unknown work order status.", "status");
        }

        var clean = search with { Search = Text.Clean(search.Search), AssetTag = Text.Upper(search.AssetTag) };
        return await repository.SearchAsync(clean, Math.Max(1, page), Math.Clamp(pageSize, 1, 200), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<WorkOrderDetails>> GetAsync(string workOrderNo, CancellationToken cancellationToken)
    {
        if (!Codes.TryNumber(workOrderNo, out var no))
        {
            return NotFound;
        }

        var wo = await repository.GetAsync(no, cancellationToken).ConfigureAwait(false);
        if (wo is null)
        {
            return NotFound;
        }

        var canManage = await access.HasAsync(MaintenancePermissions.ManageWorkOrders, cancellationToken).ConfigureAwait(false);
        var canExecute = await access.HasAsync(MaintenancePermissions.Execute, cancellationToken).ConfigureAwait(false)
                         && string.Equals(wo.AssignedUserName, context.UserName, StringComparison.OrdinalIgnoreCase);
        wo.AllowedActions = WorkOrderRules.AllowedActions(wo.Status)
            .Where(a => canManage || (canExecute && !WorkOrderRules.IsManagerOnly(a)))
            .ToList();
        return wo;
    }

    public async Task<bool> ExistsAsync(string workOrderNo, CancellationToken cancellationToken) =>
        Codes.TryNumber(workOrderNo, out var no) && await repository.GetAsync(no, cancellationToken).ConfigureAwait(false) is not null;

    public async Task<Result<WorkOrderDetails>> CreateAsync(CreateWorkOrderRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var no = await repository.CreateAsync(
            new NewWorkOrder(Text.Upper(request.AssetTag), Text.Upper(request.TicketNo), request.Title.Trim(), Text.Clean(request.Description),
                request.Priority ?? "Medium", request.DueDate, Text.Clean(request.AssignedUserName)),
            cancellationToken).ConfigureAwait(false);
        return await GetAsync(no, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<WorkOrderDetails>> ActAsync(string workOrderNo, string action, WorkOrderStepRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!WorkOrderRules.Actions.TryGetValue(action, out var step))
        {
            return Error.NotFound("UNKNOWN_ACTION", "Unknown work order step.");
        }

        if (!Codes.TryNumber(workOrderNo, out var no))
        {
            return NotFound;
        }

        if (!Text.TryRowVersion(request.RowVersion, out var expected))
        {
            return Text.InvalidRowVersion;
        }

        var canManage = await access.HasAsync(MaintenancePermissions.ManageWorkOrders, cancellationToken).ConfigureAwait(false);
        if (WorkOrderRules.IsManagerOnly(step) && !canManage)
        {
            return Error.Forbidden("MANAGER_ONLY", "Only maintenance managers can assign or cancel work orders.");
        }

        if (!canManage && !await access.HasAsync(MaintenancePermissions.Execute, cancellationToken).ConfigureAwait(false))
        {
            return Error.Forbidden("FORBIDDEN", "You do not have permission to work on work orders.");
        }

        var checklist = request.Checklist is null
            ? null
            : JsonSerializer.Serialize(request.Checklist.Select(c => new { done = c.Done, note = Text.Clean(c.Note) }));
        await repository.ActAsync(
            no,
            new WorkOrderStep(step, canManage, Text.Clean(request.AssignedUserName), request.DueDate, checklist, request.LaborCost, request.PartsCost,
                request.OtherCost, request.DowntimeMinutes, Text.Clean(request.CompletionNotes)),
            expected,
            cancellationToken).ConfigureAwait(false);
        return await GetAsync(no, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<MaintenanceDashboard>> DashboardAsync(CancellationToken cancellationToken) =>
        await repository.DashboardAsync(cancellationToken).ConfigureAwait(false);

    public async Task<Result<AssetMaintenanceSummary>> AssetSummaryAsync(string assetTag, CancellationToken cancellationToken) =>
        Codes.TryNumber(assetTag, out var tag)
            ? await repository.AssetSummaryAsync(tag, cancellationToken).ConfigureAwait(false)
            : Error.NotFound("ASSET_NOT_FOUND", "The asset does not exist.");
}
