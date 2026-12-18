using System.Text.RegularExpressions;

namespace Ams.Audit.Domain;

/// <summary>The audit campaign workflow and the values the database accepts, mirrored here for validation and the UI.</summary>
public static partial class AuditRules
{
    public static readonly IReadOnlySet<string> ScopeTypes = new HashSet<string>(StringComparer.Ordinal) { "All", "Location", "Department", "Category", "Employee", "Assets" };

    public static readonly IReadOnlySet<string> Statuses = new HashSet<string>(StringComparer.Ordinal)
    {
        "Planned", "InProgress", "Verified", "DiscrepancyFound", "UnderReview", "Approved", "Closed", "Cancelled",
    };

    /// <summary>A condition code of the Condition master (Core.Condition), or none. The database checks that it exists.</summary>
    public static bool IsConditionCode(string? value) =>
        value is null || (value.Trim().Length is > 0 and <= 20 && value.Trim().All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '.' or '_' or '-'));

    public static readonly IReadOnlySet<string> ItemFilters = new HashSet<string>(StringComparer.Ordinal) { "All", "Pending", "Found", "Missing", "Unregistered", "Discrepancy", "Unresolved" };

    public static readonly IReadOnlySet<string> ManualResults = new HashSet<string>(StringComparer.Ordinal) { "Found", "Missing", "Pending" };

    public static readonly IReadOnlySet<string> Resolutions = new HashSet<string>(StringComparer.Ordinal) { "Accepted", "AssetUpdated", "SentToRepair", "MarkedLost", "Registered" };

    /// <summary>Route action (lower case) to the procedure's step name.</summary>
    public static readonly IReadOnlyDictionary<string, string> Actions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["start"] = "Start", ["submit"] = "Submit", ["review"] = "Review", ["approve"] = "Approve", ["recount"] = "Recount", ["close"] = "Close", ["cancel"] = "Cancel",
    };

    /// <summary>The steps possible from a status, and who may take them.</summary>
    public static IReadOnlyList<string> NextSteps(string status, bool canManage, bool isAuditor, bool canApprove)
    {
        var steps = new List<string>();
        switch (status)
        {
            case "Planned":
                if (canManage) { steps.Add("Start"); steps.Add("Cancel"); }
                break;
            case "InProgress":
                if (canManage || isAuditor) steps.Add("Submit");
                if (canManage) steps.Add("Cancel");
                break;
            case "Verified":
                if (canApprove) steps.Add("Approve");
                if (canManage || canApprove) steps.Add("Recount");
                break;
            case "DiscrepancyFound":
                if (canManage) steps.Add("Review");
                if (canManage || canApprove) steps.Add("Recount");
                break;
            case "UnderReview":
                if (canApprove) steps.Add("Approve");
                if (canManage || canApprove) steps.Add("Recount");
                break;
            case "Approved":
                if (canManage || canApprove) steps.Add("Close");
                break;
        }

        return steps;
    }

    // No slash: codes appear in URLs.
    [GeneratedRegex("^[A-Z0-9][A-Z0-9._-]{0,49}$", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();

    public static bool TryCode(string? value, out string code)
    {
        code = (value ?? string.Empty).Trim().ToUpperInvariant();
        return CodePattern().IsMatch(code);
    }
}
