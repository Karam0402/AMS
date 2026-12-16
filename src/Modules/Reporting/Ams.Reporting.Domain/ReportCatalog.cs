namespace Ams.Reporting.Domain;

public enum ParameterKind { Date, Location, Department, Category, Choice, Number, Text }

public enum ColumnKind { Text, Date, DateTime, Money, Number, Decimal, Bool, Percent }

/// <summary>A filter a report accepts. Name is the query-string name and, with an @, the procedure parameter.</summary>
public sealed record ReportParameter(string Name, string Label, ParameterKind Kind, IReadOnlyList<string>? Options = null, string? Default = null);

/// <summary>A column of a report. Key is the procedure's column name. Sum adds a total row in exports.</summary>
public sealed record ReportColumn(string Key, string Header, ColumnKind Kind = ColumnKind.Text, bool Sum = false);

public sealed record ReportDefinition(
    string Key,
    string Title,
    string Module,
    string Description,
    IReadOnlyList<string> Permissions,
    string Procedure,
    IReadOnlyList<ReportParameter> Parameters,
    IReadOnlyList<ReportColumn> Columns,
    bool Landscape = true);

/// <summary>Every report, in the order shown on the reports page.</summary>
public static class ReportCatalog
{
    private static readonly string[] AssetRead = ["Asset.Assets.Read"];
    private static readonly string[] WorkOrderRead = ["Maintenance.WorkOrders.Read", "Maintenance.WorkOrders.Manage"];
    private static readonly string[] TicketRead = ["Ticket.Tickets.Read", "Ticket.Tickets.Work"];
    private static readonly string[] AuditRead = ["Audit.Campaigns.Read", "Audit.Campaigns.Manage", "Audit.Campaigns.Approve"];

    private static readonly string[] AssetStatuses = ["InStore", "Allocated", "InRepair", "Retired", "Lost", "Disposed"];

    private static ReportParameter From(string def = "-3m") => new("fromDate", "From", ParameterKind.Date, Default: def);

    private static readonly ReportParameter To = new("toDate", "To", ParameterKind.Date, Default: "today");
    private static readonly ReportParameter Location = new("locationCode", "Location", ParameterKind.Location);
    private static readonly ReportParameter Department = new("departmentCode", "Department", ParameterKind.Department);
    private static readonly ReportParameter Category = new("categoryCode", "Category", ParameterKind.Category);

    public static readonly IReadOnlyList<ReportDefinition> All =
    [
        new("asset-register", "Asset register", "Assets", "Every asset with its classification, location, owner, purchase and warranty.", AssetRead,
            "Reporting.usp_AssetRegister",
            [new("status", "Status", ParameterKind.Choice, AssetStatuses), Location, Department, Category],
            [
                new("AssetTag", "Tag"), new("Name", "Name"), new("Category", "Category"), new("AssetType", "Type"), new("Classification", "Classification"),
                new("SerialNumber", "Serial number"), new("Manufacturer", "Manufacturer"), new("Model", "Model"), new("Status", "Status"), new("Condition", "Condition"),
                new("Location", "Location"), new("Department", "Department"), new("AssignedTo", "Assigned to"), new("Vendor", "Vendor"),
                new("PurchaseDate", "Purchased", ColumnKind.Date), new("PurchaseCost", "Cost", ColumnKind.Money, true), new("Currency", "Currency"),
                new("InvoiceNumber", "Invoice"), new("WarrantyExpiry", "Warranty ends", ColumnKind.Date), new("RegisteredAt", "Registered", ColumnKind.DateTime),
            ]),
        new("asset-summary", "Assets by group", "Assets", "Counts by status and purchase value per category, location, department or status.", AssetRead,
            "Reporting.usp_AssetSummary",
            [new("groupBy", "Group by", ParameterKind.Choice, ["Category", "Location", "Department", "Status"], "Category"), Location, Department, Category],
            [
                new("Group", "Group"), new("Assets", "Assets", ColumnKind.Number, true), new("Allocated", "Allocated", ColumnKind.Number, true),
                new("InStore", "In store", ColumnKind.Number, true), new("InRepair", "In repair", ColumnKind.Number, true), new("Lost", "Lost", ColumnKind.Number, true),
                new("Retired", "Retired", ColumnKind.Number, true), new("PurchaseValue", "Purchase value", ColumnKind.Money, true),
            ],
            Landscape: false),
        new("warranty-expiry", "Warranty expiry", "Assets", "Warranties ending soon, and those that ended in the last 30 days.", AssetRead,
            "Reporting.usp_WarrantyExpiry",
            [new("days", "Ending within (days)", ParameterKind.Number, Default: "90"), Location, Department, Category],
            [
                new("AssetTag", "Tag"), new("Name", "Name"), new("Category", "Category"), new("SerialNumber", "Serial number"), new("Vendor", "Vendor"),
                new("WarrantyStart", "Warranty start", ColumnKind.Date), new("WarrantyExpiry", "Warranty ends", ColumnKind.Date), new("DaysLeft", "Days left", ColumnKind.Number),
                new("Status", "Status"), new("Location", "Location"), new("AssignedTo", "Assigned to"),
            ]),
        new("asset-movements", "Asset movements", "Assets", "Allocations, returns, transfers, status changes and disposals in a period.", AssetRead,
            "Reporting.usp_Movements",
            [From("-1m"), To, Location, Department, Category],
            [
                new("EffectiveDate", "Date", ColumnKind.Date), new("AssetTag", "Tag"), new("Name", "Name"), new("MovementType", "Movement"),
                new("FromStatus", "From status"), new("ToStatus", "To status"), new("FromLocation", "From location"), new("ToLocation", "To location"),
                new("FromUser", "From user"), new("ToUser", "To user"), new("Remarks", "Remarks"), new("RecordedBy", "Recorded by"),
            ]),
        new("disposals", "Disposals", "Assets", "Assets disposed of in a period, with method, value received and gain or loss against cost.", AssetRead,
            "Reporting.usp_Disposals",
            [From("-1y"), To, Location, Department, Category],
            [
                new("DisposedAt", "Disposed", ColumnKind.Date), new("AssetTag", "Tag"), new("Name", "Name"), new("Category", "Category"), new("SerialNumber", "Serial number"),
                new("DisposalMethod", "Method"), new("DisposalValue", "Value received", ColumnKind.Money, true), new("PurchaseDate", "Purchased", ColumnKind.Date),
                new("PurchaseCost", "Cost", ColumnKind.Money, true), new("GainOrLoss", "Gain or loss", ColumnKind.Money, true), new("LastLocation", "Last location"),
            ]),
        new("work-orders", "Work orders", "Maintenance", "Work orders due in a period with technician, cost and downtime.", WorkOrderRead,
            "Reporting.usp_WorkOrders",
            [From(), To, new("status", "Status", ParameterKind.Choice, ["Active", "Open", "InProgress", "OnHold", "Completed", "Cancelled"]), Location, Category],
            [
                new("WorkOrderNo", "Work order"), new("WorkType", "Type"), new("Title", "Title"), new("AssetTag", "Asset"), new("AssetName", "Asset name"),
                new("Priority", "Priority"), new("Status", "Status"), new("DueDate", "Due", ColumnKind.Date), new("Overdue", "Overdue", ColumnKind.Bool),
                new("Technician", "Technician"), new("PlanCode", "Plan"), new("TicketNo", "Ticket"), new("CompletedAt", "Completed", ColumnKind.DateTime),
                new("DowntimeMinutes", "Downtime (min)", ColumnKind.Number, true), new("LaborCost", "Labour", ColumnKind.Money, true),
                new("PartsCost", "Parts", ColumnKind.Money, true), new("OtherCost", "Other", ColumnKind.Money, true), new("TotalCost", "Total cost", ColumnKind.Money, true),
            ]),
        new("maintenance-cost", "Maintenance cost by asset", "Maintenance", "Completed work orders per asset in a period: preventive and corrective counts, cost and downtime.", WorkOrderRead,
            "Reporting.usp_MaintenanceCost",
            [From("-1y"), To, Location, Category],
            [
                new("AssetTag", "Asset"), new("AssetName", "Name"), new("Category", "Category"), new("Location", "Location"),
                new("WorkOrders", "Work orders", ColumnKind.Number, true), new("Preventive", "Preventive", ColumnKind.Number, true), new("Corrective", "Corrective", ColumnKind.Number, true),
                new("LaborCost", "Labour", ColumnKind.Money, true), new("PartsCost", "Parts", ColumnKind.Money, true), new("OtherCost", "Other", ColumnKind.Money, true),
                new("TotalCost", "Total", ColumnKind.Money, true), new("DowntimeMinutes", "Downtime (min)", ColumnKind.Number, true), new("PurchaseCost", "Asset cost", ColumnKind.Money),
            ]),
        new("tickets", "Tickets", "Service desk", "Tickets raised in a period with assignee, SLA outcome, time to resolve and root cause.", TicketRead,
            "Reporting.usp_Tickets",
            [From("-1m"), To, new("status", "Status", ParameterKind.Choice, ["Open", "New", "Assigned", "InProgress", "OnHold", "Resolved", "Closed"])],
            [
                new("TicketNo", "Ticket"), new("Title", "Title"), new("Category", "Category"), new("Priority", "Priority"), new("Severity", "Severity"), new("Status", "Status"),
                new("AssetTag", "Asset"), new("ReportedBy", "Reported by"), new("Assignee", "Assignee"), new("RaisedAt", "Raised", ColumnKind.DateTime),
                new("ResolvedAt", "Resolved", ColumnKind.DateTime), new("ResponseMet", "Response in SLA", ColumnKind.Bool), new("ResolutionMet", "Resolution in SLA", ColumnKind.Bool),
                new("HoursToResolve", "Hours to resolve", ColumnKind.Decimal), new("EscalationLevel", "Escalation", ColumnKind.Number), new("ReopenCount", "Reopened", ColumnKind.Number),
                new("RootCause", "Root cause"),
            ]),
        new("sla-compliance", "SLA compliance", "Service desk", "Per category and priority: tickets raised and resolved, share within response and resolution targets, average time to resolve.", TicketRead,
            "Reporting.usp_SlaCompliance",
            [From(), To],
            [
                new("Category", "Category"), new("Priority", "Priority"), new("Raised", "Raised", ColumnKind.Number, true), new("Resolved", "Resolved", ColumnKind.Number, true),
                new("StillOpen", "Open", ColumnKind.Number, true), new("ResponseMetPercent", "Response in SLA", ColumnKind.Percent),
                new("ResolutionMetPercent", "Resolution in SLA", ColumnKind.Percent), new("AvgHoursToResolve", "Avg hours to resolve", ColumnKind.Decimal),
                new("Escalated", "Escalated", ColumnKind.Number, true), new("Reopened", "Reopened", ColumnKind.Number, true),
            ],
            Landscape: false),
        new("audit-discrepancies", "Audit discrepancies", "Asset audit", "Discrepancies found by audits started in a period, or by one campaign, with how each was reconciled.", AuditRead,
            "Reporting.usp_AuditDiscrepancies",
            [From("-1y"), To, new("campaignCode", "Campaign code", ParameterKind.Text)],
            [
                new("Campaign", "Campaign"), new("CampaignStatus", "Campaign status"), new("AssetTag", "Tag or code"), new("Name", "Name"), new("Result", "Result"),
                new("Issues", "Discrepancy"), new("ExpectedLocation", "Expected at"), new("FoundLocation", "Found at"), new("ExpectedOwner", "Expected with"),
                new("FoundOwner", "Found with"), new("Condition", "Condition"), new("ScannedBy", "Scanned by"), new("ScannedAt", "Scanned", ColumnKind.DateTime),
                new("Resolution", "Reconciliation"), new("ResolutionNotes", "Notes"), new("ResolvedBy", "Reconciled by"),
            ]),
    ];

    public static ReportDefinition? Find(string key) => All.FirstOrDefault(r => string.Equals(r.Key, key, StringComparison.OrdinalIgnoreCase));

    /// <summary>Resolves a default such as "today", "-3m", "-1y" or "-30d" to a date.</summary>
    public static DateOnly ResolveDate(string text, DateOnly today)
    {
        if (text == "today")
        {
            return today;
        }

        var n = int.Parse(text[1..^1], System.Globalization.CultureInfo.InvariantCulture);
        return text[^1] switch
        {
            'd' => today.AddDays(-n),
            'm' => today.AddMonths(-n),
            'y' => today.AddYears(-n),
            _ => throw new FormatException("Unknown relative date " + text),
        };
    }
}
