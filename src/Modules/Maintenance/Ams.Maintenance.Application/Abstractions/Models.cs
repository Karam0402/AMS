using System.Text.Json.Serialization;

namespace Ams.Maintenance.Application.Abstractions;

/// <summary>Rows with a SQL row version expose it to clients as a base64 <c>rowVersion</c>.</summary>
public abstract class Versioned
{
    [JsonIgnore]
    public byte[] RowVer { get; init; } = [];

    public string RowVersion => Ams.SharedKernel.Api.RowVersion.Encode(RowVer);
}

// ---------- Plans ----------

public sealed class PlanListItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string AssetTag { get; init; }
    public required string AssetName { get; init; }
    public required string Frequency { get; init; }
    public int IntervalCount { get; init; }
    public DateTime NextDueDate { get; init; }
    public int LeadDays { get; init; }
    public required string Priority { get; init; }
    public string? AssignedUserName { get; init; }
    public string? AssignedUserDisplayName { get; init; }
    public bool IsActive { get; init; }
    public long OpenWorkOrders { get; init; }
}

public sealed class PlanDetails : Versioned
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string AssetTag { get; init; }
    public required string AssetName { get; init; }
    public required string Frequency { get; init; }
    public int IntervalCount { get; init; }
    public DateTime StartDate { get; init; }
    public DateTime NextDueDate { get; init; }
    public int LeadDays { get; init; }
    public required string Priority { get; init; }
    public string? AssignedUserName { get; init; }
    public string? AssignedUserDisplayName { get; init; }
    public int? EstimatedMinutes { get; init; }
    public decimal? EstimatedCost { get; init; }
    public string? Instructions { get; init; }
    public string? ChecklistJson { get; init; }
    public bool IsActive { get; init; }
    public DateTime? LastGeneratedAt { get; init; }
    public DateTime CreatedAt { get; init; }

    /// <summary>The next five due dates, comma separated (yyyy-MM-dd).</summary>
    public string? UpcomingDates { get; init; }
}

public sealed record PlanFields(
    string Name, string AssetTag, string Frequency, int IntervalCount, DateOnly StartDate, int LeadDays, string Priority,
    string? AssignedUserName, int? EstimatedMinutes, decimal? EstimatedCost, string? Instructions, string? ChecklistJson, bool IsActive);

// ---------- Work orders ----------

public sealed class WorkOrderListItem
{
    public required string WorkOrderNo { get; init; }
    public required string WorkType { get; init; }
    public required string Title { get; init; }
    public required string AssetTag { get; init; }
    public required string AssetName { get; init; }
    public required string Priority { get; init; }
    public required string Status { get; init; }
    public DateTime DueDate { get; init; }
    public string? AssignedUserDisplayName { get; init; }
    public string? PlanCode { get; init; }
    public string? TicketNo { get; init; }
    public bool IsOverdue { get; init; }
    public decimal TotalCost { get; init; }
    public DateTime? CompletedAt { get; init; }
}

public sealed class WorkOrderDetails : Versioned
{
    public required string WorkOrderNo { get; init; }
    public required string WorkType { get; init; }
    public required string Title { get; init; }
    public string? Description { get; init; }
    public required string AssetTag { get; init; }
    public required string AssetName { get; init; }
    public required string Priority { get; init; }
    public required string Status { get; init; }
    public DateTime DueDate { get; init; }
    public string? AssignedUserName { get; init; }
    public string? AssignedUserDisplayName { get; init; }
    public string? PlanCode { get; init; }
    public string? PlanName { get; init; }
    public string? TicketNo { get; init; }
    public DateTime? StartedAt { get; init; }
    public DateTime? CompletedAt { get; init; }
    public int? DowntimeMinutes { get; init; }
    public decimal? LaborCost { get; init; }
    public decimal? PartsCost { get; init; }
    public decimal? OtherCost { get; init; }
    public decimal TotalCost { get; init; }
    public string? ChecklistJson { get; init; }
    public string? CompletionNotes { get; init; }
    public string? CreatedByName { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? ModifiedAt { get; init; }
    public bool IsOverdue { get; init; }

    /// <summary>Steps the caller may take now.</summary>
    public IReadOnlyList<string> AllowedActions { get; set; } = [];
}

public sealed record WorkOrderSearch(string? Search, string? Status, string? WorkType, string? AssetTag, bool AssignedToMe, bool Overdue, int? DueWithinDays);

public sealed record NewWorkOrder(string? AssetTag, string? TicketNo, string Title, string? Description, string Priority, DateOnly? DueDate, string? AssignedUserName);

public sealed record WorkOrderStep(
    string Action, bool CanManage, string? AssignedUserName, DateOnly? DueDate, string? ChecklistJson,
    decimal? LaborCost, decimal? PartsCost, decimal? OtherCost, int? DowntimeMinutes, string? CompletionNotes);

public sealed class MaintenanceDashboard
{
    public required MaintenanceTotals Totals { get; init; }
    public required IReadOnlyList<MaintenanceMonth> Months { get; init; }
    public required IReadOnlyList<CostlyAsset> TopAssets { get; init; }
}

public sealed class MaintenanceTotals
{
    public int OpenCount { get; init; }
    public int InProgressCount { get; init; }
    public int OnHoldCount { get; init; }
    public int OverdueCount { get; init; }
    public int DueSoonCount { get; init; }
    public int CompletedThisMonth { get; init; }
    public decimal CostThisMonth { get; init; }
    public int DowntimeMinutesThisMonth { get; init; }
    public int ActivePlans { get; init; }
    public decimal? PreventiveCompliancePercent { get; init; }
}

public sealed class MaintenanceMonth
{
    public required string Month { get; init; }
    public int Completed { get; init; }
    public decimal Cost { get; init; }
    public int Preventive { get; init; }
    public int Corrective { get; init; }
}

public sealed class CostlyAsset
{
    public required string AssetTag { get; init; }
    public required string AssetName { get; init; }
    public int WorkOrders { get; init; }
    public decimal Cost { get; init; }
    public int DowntimeMinutes { get; init; }
}

public sealed class AssetMaintenanceSummary
{
    public int TotalTickets { get; init; }
    public int OpenTickets { get; init; }
    public int ResolvedTickets { get; init; }
    public int TotalWorkOrders { get; init; }
    public int OpenWorkOrders { get; init; }
    public int CompletedWorkOrders { get; init; }
    public int DowntimeMinutes { get; init; }
    public decimal MaintenanceCost { get; init; }
    public DateTime? LastMaintenanceAt { get; init; }
    public DateTime? NextPlannedDate { get; init; }
}

// ---------- Tickets ----------

public sealed class TicketCategoryItem : Versioned
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string DefaultPriority { get; init; }
    public string? DefaultAssigneeUserName { get; init; }
    public string? DefaultAssigneeDisplayName { get; init; }
    public string? EscalationUserName { get; init; }
    public string? EscalationDisplayName { get; init; }
    public string? Description { get; init; }
    public bool IsActive { get; init; }
    public long TicketCount { get; init; }
}

public sealed record TicketCategoryFields(string Name, string DefaultPriority, string? DefaultAssigneeUserName, string? EscalationUserName, string? Description, bool IsActive);

public sealed class SlaTarget
{
    public required string Priority { get; init; }
    public int ResponseMinutes { get; init; }
    public int ResolutionMinutes { get; init; }
    public bool IsDefault { get; init; }
}

public sealed class WorkflowStep
{
    public required string FromStatus { get; init; }
    public required string ToStatus { get; init; }
}

/// <summary>One weekday of the SLA clock (1 = Monday ... 7 = Sunday); times are HH:mm in the tenant's time zone.</summary>
public sealed class SlaWorkingDay
{
    public int Day { get; init; }
    public bool IsWorking { get; init; }
    public required string StartTime { get; init; }
    public required string EndTime { get; init; }
}

/// <summary>A whole day when the SLA clock stops; Date is yyyy-MM-dd.</summary>
public sealed class SlaHoliday
{
    public required string Date { get; init; }
    public required string Name { get; init; }
}

/// <summary>When the SLA clock runs: "24x7", or "Working" (only the working hours of working days that are not holidays).</summary>
public sealed record SlaClock(string Mode, IReadOnlyList<SlaWorkingDay> Days, IReadOnlyList<SlaHoliday> Holidays);

public sealed record TicketSettings(IReadOnlyList<SlaTarget> Sla, IReadOnlyList<WorkflowStep> Workflow, bool IsCustomWorkflow, SlaClock Clock);

public sealed class TicketListItem
{
    public required string TicketNo { get; init; }
    public required string Title { get; init; }
    public required string CategoryName { get; init; }
    public required string Priority { get; init; }
    public required string Severity { get; init; }
    public required string Status { get; init; }
    public string? AssetTag { get; init; }
    public string? AssetName { get; init; }
    public string? ReportedByName { get; init; }
    public string? AssignedUserDisplayName { get; init; }
    public DateTime ResponseDueAt { get; init; }
    public DateTime ResolutionDueAt { get; init; }
    public int EscalationLevel { get; init; }
    public bool ResponseBreached { get; init; }
    public bool ResolutionBreached { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? ModifiedAt { get; init; }
}

public sealed class TicketDetails : Versioned
{
    public required string TicketNo { get; init; }
    public required string Title { get; init; }
    public string? Description { get; init; }
    public required string CategoryCode { get; init; }
    public required string CategoryName { get; init; }
    public required string Priority { get; init; }
    public required string Severity { get; init; }
    public required string Status { get; init; }
    public string? AssetTag { get; init; }
    public string? AssetName { get; init; }
    public string? ReportedByUserName { get; init; }
    public string? ReportedByName { get; init; }
    public string? AssignedUserName { get; init; }
    public string? AssignedUserDisplayName { get; init; }
    public string? EscalatedToName { get; init; }
    public DateTime ResponseDueAt { get; init; }
    public DateTime ResolutionDueAt { get; init; }
    public DateTime? FirstRespondedAt { get; init; }
    public DateTime? ResolvedAt { get; init; }
    public DateTime? ClosedAt { get; init; }
    public DateTime? OnHoldSince { get; init; }
    public int OnHoldMinutes { get; init; }
    public int ReopenCount { get; init; }
    public int EscalationLevel { get; init; }
    public DateTime? EscalatedAt { get; init; }
    public string? RootCause { get; init; }
    public string? Resolution { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? ModifiedAt { get; init; }
    public bool ResponseBreached { get; init; }
    public bool ResolutionBreached { get; init; }
    public bool IsReporter { get; init; }

    /// <summary>Statuses the caller may move the ticket to now.</summary>
    public IReadOnlyList<string> NextStatuses { get; set; } = [];

    /// <summary>Whether the caller can assign, edit, escalate and add internal notes.</summary>
    public bool CanWork { get; set; }
}

public sealed record TicketSearch(
    string? Search, string? Status, string? Priority, string? CategoryCode, string? AssignedUserName, bool AssignedToMe, bool Unassigned,
    string? AssetTag, bool Breached, bool Escalated);

public sealed record NewTicket(string Title, string? Description, string CategoryCode, string? Priority, string Severity, string? AssetTag, string? ReportedByUserName, string? AssignedUserName);

public sealed record TicketFields(string Title, string? Description, string CategoryCode, string Priority, string Severity, string? AssetTag);

public sealed class TicketComment
{
    public long CommentId { get; init; }
    public required string Body { get; init; }
    public bool IsInternal { get; init; }
    public string? AuthorName { get; init; }
    public DateTime CreatedAt { get; init; }
}

public sealed class TicketEvent
{
    public long EventId { get; init; }
    public required string EventType { get; init; }
    public string? FromStatus { get; init; }
    public string? ToStatus { get; init; }
    public string? FromUserName { get; init; }
    public string? ToUserName { get; init; }
    public string? Remarks { get; init; }
    public string? ByName { get; init; }
    public DateTime CreatedAt { get; init; }
}

public sealed record TicketActivity(IReadOnlyList<TicketComment> Comments, IReadOnlyList<TicketEvent> Events);

public sealed class TicketDashboard
{
    public required TicketTotals Totals { get; init; }
    public required IReadOnlyList<TicketDay> Trend { get; init; }
    public required IReadOnlyList<TicketCategoryCount> ByCategory { get; init; }
}

public sealed class TicketTotals
{
    public int OpenCount { get; init; }
    public int NewCount { get; init; }
    public int AssignedCount { get; init; }
    public int InProgressCount { get; init; }
    public int OnHoldCount { get; init; }
    public int ResolvedCount { get; init; }
    public int UnassignedCount { get; init; }
    public int BreachedCount { get; init; }
    public int EscalatedCount { get; init; }
    public int OpenCritical { get; init; }
    public int OpenHigh { get; init; }
    public int OpenMedium { get; init; }
    public int OpenLow { get; init; }
    public int Raised30Days { get; init; }
    public int Resolved30Days { get; init; }
    public decimal? AvgResolutionHours { get; init; }
    public decimal? SlaCompliancePercent { get; init; }
    public int Reopened30Days { get; init; }
}

public sealed class TicketDay
{
    public DateTime Day { get; init; }
    public int Raised { get; init; }
    public int Resolved { get; init; }
}

public sealed class TicketCategoryCount
{
    public required string CategoryName { get; init; }
    public int OpenCount { get; init; }
}

public sealed class JobTenant
{
    public int TenantId { get; init; }
    public required string Code { get; init; }
}
