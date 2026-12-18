using System.Text.Json;
using Ams.Maintenance.Application.Abstractions;
using Ams.Maintenance.Domain;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Results;
using FluentValidation;

namespace Ams.Maintenance.Application.Tickets;

/// <summary>A new ticket. Priority defaults to the category's. Only agents may raise on someone's behalf (reportedByUserName) or choose the assignee.</summary>
public sealed record RaiseTicketRequest(string Title, string? Description, string CategoryCode, string? Priority, string? Severity, string? AssetTag, string? ReportedByUserName, string? AssignedUserName);

public sealed record UpdateTicketRequest(string Title, string? Description, string CategoryCode, string Priority, string Severity, string? AssetTag, string? RowVersion);

public sealed record AssignTicketRequest(string? AssignedUserName, string? Remarks, string? RowVersion);

/// <summary>Moves a ticket to another status. Resolution is required to resolve; root cause is optional.</summary>
public sealed record ChangeTicketStatusRequest(string Status, string? Remarks, string? Resolution, string? RootCause, string? RowVersion);

public sealed record EscalateTicketRequest(string? Remarks);

public sealed record AddCommentRequest(string Body, bool IsInternal);

public sealed record SaveTicketCategoryRequest(string Name, string? DefaultPriority, string? DefaultAssigneeUserName, string? EscalationUserName, string? Description, bool IsActive, string? RowVersion);

public sealed record SaveTicketSettingsRequest(IReadOnlyList<SlaTargetInput>? Sla, IReadOnlyList<WorkflowStepInput>? Workflow, SlaClockInput? Clock = null);

/// <summary>The SLA clock: Mode "24x7" or "Working", all seven days (1 = Monday), and the holidays. Null keeps the current clock.</summary>
public sealed record SlaClockInput(string Mode, IReadOnlyList<SlaWorkingDayInput> Days, IReadOnlyList<SlaHolidayInput>? Holidays);

public sealed record SlaWorkingDayInput(int Day, bool IsWorking, string StartTime, string EndTime);

public sealed record SlaHolidayInput(string Date, string Name);

public sealed record SlaTargetInput(string Priority, int ResponseMinutes, int ResolutionMinutes);

public sealed record WorkflowStepInput(string From, string To);

public sealed record CategorySaved(string Code, bool Created);

public sealed class RaiseTicketRequestValidator : AbstractValidator<RaiseTicketRequest>
{
    public RaiseTicketRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200).WithName("title").WithErrorCode("INVALID_TITLE");
        RuleFor(x => x.Description).MaximumLength(4000).WithName("description");
        RuleFor(x => x.CategoryCode).NotEmpty().WithName("categoryCode").WithMessage("Choose a category.").WithErrorCode("UNKNOWN_CATEGORY");
        RuleFor(x => x.Priority).Must(p => p is null || Priorities.All.Contains(p)).WithName("priority").WithErrorCode("INVALID_PRIORITY");
        RuleFor(x => x.Severity).Must(s => s is null || TicketRules.Severities.Contains(s)).WithName("severity").WithErrorCode("INVALID_SEVERITY");
    }
}

public sealed class UpdateTicketRequestValidator : AbstractValidator<UpdateTicketRequest>
{
    public UpdateTicketRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200).WithName("title").WithErrorCode("INVALID_TITLE");
        RuleFor(x => x.Description).MaximumLength(4000).WithName("description");
        RuleFor(x => x.CategoryCode).NotEmpty().WithName("categoryCode").WithErrorCode("UNKNOWN_CATEGORY");
        RuleFor(x => x.Priority).Must(p => Priorities.All.Contains(p)).WithName("priority").WithErrorCode("INVALID_PRIORITY");
        RuleFor(x => x.Severity).Must(s => TicketRules.Severities.Contains(s)).WithName("severity").WithErrorCode("INVALID_SEVERITY");
    }
}

public sealed class ChangeTicketStatusRequestValidator : AbstractValidator<ChangeTicketStatusRequest>
{
    public ChangeTicketStatusRequestValidator()
    {
        RuleFor(x => x.Status).Must(s => TicketRules.Statuses.Contains(s) && s != TicketRules.New).WithName("status").WithErrorCode("INVALID_STATUS");
        RuleFor(x => x.Remarks).MaximumLength(500).WithName("remarks");
        RuleFor(x => x.Resolution).MaximumLength(2000).WithName("resolution");
        RuleFor(x => x.RootCause).MaximumLength(2000).WithName("rootCause");
    }
}

public sealed class AddCommentRequestValidator : AbstractValidator<AddCommentRequest>
{
    public AddCommentRequestValidator() =>
        RuleFor(x => x.Body).NotEmpty().MaximumLength(4000).WithName("body").WithErrorCode("INVALID_COMMENT");
}

public sealed class SaveTicketCategoryRequestValidator : AbstractValidator<SaveTicketCategoryRequest>
{
    public SaveTicketCategoryRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithName("name").WithErrorCode("INVALID_NAME");
        RuleFor(x => x.DefaultPriority).Must(p => p is null || Priorities.All.Contains(p)).WithName("defaultPriority").WithErrorCode("INVALID_PRIORITY");
        RuleFor(x => x.Description).MaximumLength(500).WithName("description");
    }
}

public interface ITicketService
{
    Task<Result<PagedList<TicketListItem>>> SearchAsync(TicketSearch search, int page, int pageSize, CancellationToken cancellationToken);

    Task<Result<TicketDetails>> GetAsync(string ticketNo, CancellationToken cancellationToken);

    Task<bool> VisibleAsync(string ticketNo, CancellationToken cancellationToken);

    Task<Result<TicketDetails>> RaiseAsync(RaiseTicketRequest request, CancellationToken cancellationToken);

    Task<Result<TicketDetails>> UpdateAsync(string ticketNo, UpdateTicketRequest request, CancellationToken cancellationToken);

    Task<Result<TicketDetails>> AssignAsync(string ticketNo, AssignTicketRequest request, CancellationToken cancellationToken);

    Task<Result<TicketDetails>> ChangeStatusAsync(string ticketNo, ChangeTicketStatusRequest request, CancellationToken cancellationToken);

    Task<Result<TicketDetails>> EscalateAsync(string ticketNo, EscalateTicketRequest request, CancellationToken cancellationToken);

    Task<Result<TicketActivity>> CommentAsync(string ticketNo, AddCommentRequest request, CancellationToken cancellationToken);

    Task<Result<TicketActivity>> ActivityAsync(string ticketNo, CancellationToken cancellationToken);

    Task<Result<TicketDashboard>> DashboardAsync(CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<TicketCategoryItem>>> ListCategoriesAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<Result<CategorySaved>> SaveCategoryAsync(string code, SaveTicketCategoryRequest request, CancellationToken cancellationToken);

    Task<Result<TicketSettings>> GetSettingsAsync(CancellationToken cancellationToken);

    Task<Result<TicketSettings>> SaveSettingsAsync(SaveTicketSettingsRequest request, CancellationToken cancellationToken);
}

public sealed class TicketService(ITicketRepository repository, ICallerAccess access) : ITicketService
{
    private static readonly Error NotFound = Error.NotFound("TICKET_NOT_FOUND", "The ticket does not exist.");

    /// <summary>People who may only raise tickets see the ones they reported or are assigned.</summary>
    private async Task<bool> OnlyMineAsync(CancellationToken ct) =>
        !await access.HasAsync(MaintenancePermissions.ReadTickets, ct).ConfigureAwait(false)
        && !await access.HasAsync(MaintenancePermissions.WorkTickets, ct).ConfigureAwait(false);

    private Task<bool> CanWorkAsync(CancellationToken ct) => access.HasAsync(MaintenancePermissions.WorkTickets, ct);

    public async Task<Result<PagedList<TicketListItem>>> SearchAsync(TicketSearch search, int page, int pageSize, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        if (search.Status is not null && search.Status != "Open" && !TicketRules.Statuses.Contains(search.Status))
        {
            return Error.Validation("INVALID_STATUS", "Unknown ticket status.", "status");
        }

        var clean = search with
        {
            Search = Text.Clean(search.Search),
            CategoryCode = Text.Upper(search.CategoryCode),
            AssetTag = Text.Upper(search.AssetTag),
            AssignedUserName = Text.Clean(search.AssignedUserName),
        };
        return await repository.SearchAsync(clean, await OnlyMineAsync(cancellationToken).ConfigureAwait(false), Math.Max(1, page), Math.Clamp(pageSize, 1, 200), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<TicketDetails>> GetAsync(string ticketNo, CancellationToken cancellationToken)
    {
        if (!Codes.TryNumber(ticketNo, out var no))
        {
            return NotFound;
        }

        var (ticket, next) = await repository.GetAsync(no, await OnlyMineAsync(cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
        if (ticket is null)
        {
            return NotFound;
        }

        ticket.CanWork = await CanWorkAsync(cancellationToken).ConfigureAwait(false);
        ticket.NextStatuses = ticket.CanWork
            ? next.ToList()
            : ticket.IsReporter ? next.Where(s => TicketRules.ReporterMay(ticket.Status, s)).ToList() : [];
        return ticket;
    }

    public async Task<bool> VisibleAsync(string ticketNo, CancellationToken cancellationToken) =>
        Codes.TryNumber(ticketNo, out var no)
        && (await repository.GetAsync(no, await OnlyMineAsync(cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false)).Ticket is not null;

    public async Task<Result<TicketDetails>> RaiseAsync(RaiseTicketRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var canWork = await CanWorkAsync(cancellationToken).ConfigureAwait(false);
        if (!canWork && (Text.Clean(request.ReportedByUserName) is not null || Text.Clean(request.AssignedUserName) is not null))
        {
            return Error.Forbidden("AGENT_ONLY", "Only support agents can raise tickets for someone else or choose the assignee.");
        }

        var no = await repository.CreateAsync(
            new NewTicket(request.Title.Trim(), Text.Clean(request.Description), request.CategoryCode.Trim().ToUpperInvariant(), request.Priority,
                request.Severity ?? "S3", Text.Upper(request.AssetTag), Text.Clean(request.ReportedByUserName), Text.Clean(request.AssignedUserName)),
            cancellationToken).ConfigureAwait(false);
        return await GetAsync(no, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<TicketDetails>> UpdateAsync(string ticketNo, UpdateTicketRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Codes.TryNumber(ticketNo, out var no))
        {
            return NotFound;
        }

        if (!Text.TryRowVersion(request.RowVersion, out var expected))
        {
            return Text.InvalidRowVersion;
        }

        await repository.UpdateAsync(no, new TicketFields(request.Title.Trim(), Text.Clean(request.Description), request.CategoryCode.Trim().ToUpperInvariant(),
            request.Priority, request.Severity, Text.Upper(request.AssetTag)), expected, cancellationToken).ConfigureAwait(false);
        return await GetAsync(no, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<TicketDetails>> AssignAsync(string ticketNo, AssignTicketRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Codes.TryNumber(ticketNo, out var no))
        {
            return NotFound;
        }

        if (!Text.TryRowVersion(request.RowVersion, out var expected))
        {
            return Text.InvalidRowVersion;
        }

        await repository.AssignAsync(no, Text.Clean(request.AssignedUserName), Text.Clean(request.Remarks), expected, cancellationToken).ConfigureAwait(false);
        return await GetAsync(no, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<TicketDetails>> ChangeStatusAsync(string ticketNo, ChangeTicketStatusRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Codes.TryNumber(ticketNo, out var no))
        {
            return NotFound;
        }

        if (!Text.TryRowVersion(request.RowVersion, out var expected))
        {
            return Text.InvalidRowVersion;
        }

        await repository.ChangeStatusAsync(no, request.Status, await CanWorkAsync(cancellationToken).ConfigureAwait(false), await OnlyMineAsync(cancellationToken).ConfigureAwait(false),
            Text.Clean(request.Remarks), Text.Clean(request.Resolution), Text.Clean(request.RootCause), expected, cancellationToken).ConfigureAwait(false);
        return await GetAsync(no, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<TicketDetails>> EscalateAsync(string ticketNo, EscalateTicketRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Codes.TryNumber(ticketNo, out var no))
        {
            return NotFound;
        }

        await repository.EscalateAsync(no, Text.Clean(request.Remarks), cancellationToken).ConfigureAwait(false);
        return await GetAsync(no, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<TicketActivity>> CommentAsync(string ticketNo, AddCommentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Codes.TryNumber(ticketNo, out var no))
        {
            return NotFound;
        }

        await repository.CommentAsync(no, request.Body.Trim(), request.IsInternal, await CanWorkAsync(cancellationToken).ConfigureAwait(false),
            await OnlyMineAsync(cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
        return await ActivityAsync(no, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<TicketActivity>> ActivityAsync(string ticketNo, CancellationToken cancellationToken)
    {
        if (!Codes.TryNumber(ticketNo, out var no))
        {
            return NotFound;
        }

        return await repository.ActivityAsync(no, await OnlyMineAsync(cancellationToken).ConfigureAwait(false), await CanWorkAsync(cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<TicketDashboard>> DashboardAsync(CancellationToken cancellationToken) =>
        await repository.DashboardAsync(cancellationToken).ConfigureAwait(false);

    public async Task<Result<IReadOnlyList<TicketCategoryItem>>> ListCategoriesAsync(bool includeInactive, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<TicketCategoryItem>>.Success(await repository.ListCategoriesAsync(includeInactive, cancellationToken).ConfigureAwait(false));

    public async Task<Result<CategorySaved>> SaveCategoryAsync(string code, SaveTicketCategoryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Codes.TryCode(code, out var c))
        {
            return Error.Validation("INVALID_CODE", "Use letters, digits and . _ - (up to 50).", "code");
        }

        if (!Text.TryRowVersion(request.RowVersion, out var expected))
        {
            return Text.InvalidRowVersion;
        }

        var created = await repository.SaveCategoryAsync(c, new TicketCategoryFields(request.Name.Trim(), request.DefaultPriority ?? "Medium",
            Text.Clean(request.DefaultAssigneeUserName), Text.Clean(request.EscalationUserName), Text.Clean(request.Description), request.IsActive), expected, cancellationToken).ConfigureAwait(false);
        return new CategorySaved(c, created);
    }

    public async Task<Result<TicketSettings>> GetSettingsAsync(CancellationToken cancellationToken) =>
        await repository.GetSettingsAsync(cancellationToken).ConfigureAwait(false);

    public async Task<Result<TicketSettings>> SaveSettingsAsync(SaveTicketSettingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var sla = request.Sla is null ? null : JsonSerializer.Serialize(request.Sla.Select(s => new { priority = s.Priority, responseMinutes = s.ResponseMinutes, resolutionMinutes = s.ResolutionMinutes }));
        var flow = request.Workflow is null ? null : JsonSerializer.Serialize(request.Workflow.Select(s => new { from = s.From, to = s.To }));
        var clock = request.Clock is null ? null : JsonSerializer.Serialize(new
        {
            mode = request.Clock.Mode,
            days = (request.Clock.Days ?? []).Select(d => new { day = d.Day, isWorking = d.IsWorking, start = d.StartTime, end = d.EndTime }),
            holidays = (request.Clock.Holidays ?? []).Select(h => new { date = h.Date, name = h.Name }),
        });
        await repository.SaveSettingsAsync(sla, flow, clock, cancellationToken).ConfigureAwait(false);
        return await repository.GetSettingsAsync(cancellationToken).ConfigureAwait(false);
    }
}
