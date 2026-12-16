namespace Ams.Maintenance.Domain;

public static class Priorities
{
    public static readonly IReadOnlyList<string> All = ["Critical", "High", "Medium", "Low"];
}

public static class Frequencies
{
    public static readonly IReadOnlyList<string> All = ["Daily", "Weekly", "Monthly", "Quarterly", "Yearly"];
}

/// <summary>Work order steps and the statuses they lead to. The procedure Maintenance.usp_WorkOrder_Act enforces the same rules.</summary>
public static class WorkOrderRules
{
    public const string Open = "Open";
    public const string InProgress = "InProgress";
    public const string OnHold = "OnHold";
    public const string Completed = "Completed";
    public const string Cancelled = "Cancelled";

    public static readonly IReadOnlyList<string> Statuses = [Open, InProgress, OnHold, Completed, Cancelled];

    /// <summary>Route name to procedure action.</summary>
    public static readonly IReadOnlyDictionary<string, string> Actions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["save"] = "Save",
        ["assign"] = "Assign",
        ["start"] = "Start",
        ["hold"] = "Hold",
        ["complete"] = "Complete",
        ["cancel"] = "Cancel",
    };

    public static bool IsManagerOnly(string action) => action is "Assign" or "Cancel";

    /// <summary>The steps a work order allows in a status (before permission checks).</summary>
    public static IReadOnlyList<string> AllowedActions(string status) => status switch
    {
        Open => ["Save", "Assign", "Start", "Cancel"],
        InProgress => ["Save", "Assign", "Hold", "Complete", "Cancel"],
        OnHold => ["Save", "Assign", "Start", "Cancel"],
        _ => [],
    };
}

/// <summary>Ticket statuses and severities.</summary>
public static class TicketRules
{
    public const string New = "New";
    public const string Assigned = "Assigned";
    public const string InProgress = "InProgress";
    public const string OnHold = "OnHold";
    public const string Resolved = "Resolved";
    public const string Closed = "Closed";

    public static readonly IReadOnlyList<string> Statuses = [New, Assigned, InProgress, OnHold, Resolved, Closed];
    public static readonly IReadOnlyList<string> Severities = ["S1", "S2", "S3", "S4"];

    public static bool IsDone(string status) => status is Resolved or Closed;

    /// <summary>Whether a person who can only raise tickets may make this change on a ticket they reported.</summary>
    public static bool ReporterMay(string from, string to) =>
        (from == Resolved && to == Closed) || (IsDone(from) && !IsDone(to));
}
