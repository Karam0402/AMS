using System.Text.Json.Serialization;

namespace Ams.Audit.Application.Abstractions;

public sealed class CampaignListItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string ScopeType { get; init; }
    public string? ScopeCode { get; init; }
    public DateTime PlannedStart { get; init; }
    public DateTime PlannedEnd { get; init; }
    public required string Status { get; init; }
    public int TotalItems { get; init; }
    public int CountedItems { get; init; }
    public int Discrepancies { get; init; }
    public int AuditorCount { get; init; }
    public bool IsAuditor { get; init; }
    public bool IsOverdue { get; init; }
}

public sealed class CampaignDetails
{
    [JsonIgnore]
    public byte[] RowVer { get; init; } = [];

    public string RowVersion => Ams.SharedKernel.Api.RowVersion.Encode(RowVer);

    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string ScopeType { get; init; }
    public string? ScopeCode { get; init; }
    public string? ScopeName { get; init; }
    public string? ScopeTagsJson { get; init; }
    public DateTime PlannedStart { get; init; }
    public DateTime PlannedEnd { get; init; }
    public string? Instructions { get; init; }
    public string? ChecklistJson { get; init; }
    public required string Status { get; init; }
    public DateTime? StartedAt { get; init; }
    public DateTime? SubmittedAt { get; init; }
    public DateTime? ApprovedAt { get; init; }
    public string? ApprovedByName { get; init; }
    public DateTime? ClosedAt { get; init; }
    public string? LastRemarks { get; init; }
    public string? CreatedByName { get; init; }
    public DateTime CreatedAt { get; init; }
    public bool IsAuditor { get; init; }
    public int TotalItems { get; init; }
    public int PendingItems { get; init; }
    public int FoundItems { get; init; }
    public int MissingItems { get; init; }
    public int UnregisteredItems { get; init; }
    public int OutOfScopeItems { get; init; }
    public int LocationMismatches { get; init; }
    public int OwnerMismatches { get; init; }
    public int DamagedItems { get; init; }
    public int DuplicateItems { get; init; }
    public int Discrepancies { get; init; }
    public int UnresolvedDiscrepancies { get; init; }
    public IReadOnlyList<CampaignAuditor> Auditors { get; set; } = [];

    /// <summary>Workflow steps the caller may take now.</summary>
    public IReadOnlyList<string> NextSteps { get; set; } = [];

    /// <summary>Whether the caller may scan and set results (in progress, and a manager or one of the auditors).</summary>
    public bool CanCount { get; set; }

    /// <summary>Whether the caller may reconcile discrepancies (under review, and a manager).</summary>
    public bool CanReconcile { get; set; }

    /// <summary>Whether the caller may change the plan (planned or in progress, and a manager).</summary>
    public bool CanEdit { get; set; }
}

public sealed class CampaignAuditor
{
    public required string UserName { get; init; }
    public required string DisplayName { get; init; }
    public int ScannedItems { get; init; }
}

public sealed class AuditItem
{
    public long ItemId { get; init; }
    public string? AssetTag { get; init; }
    public string? AssetName { get; init; }
    public string? SerialNumber { get; init; }
    public string? CategoryName { get; init; }
    public string? AssetStatus { get; init; }
    public bool InScope { get; init; }
    public required string Result { get; init; }
    public string? ScannedCode { get; init; }
    public string? Description { get; init; }
    public string? ExpectedLocationCode { get; init; }
    public string? ExpectedLocationName { get; init; }
    public string? ExpectedDepartmentName { get; init; }
    public string? ExpectedUserName { get; init; }
    public string? FoundLocationCode { get; init; }
    public string? FoundLocationName { get; init; }
    public string? FoundUserName { get; init; }
    public string? FoundUserDisplayName { get; init; }
    public string? Condition { get; init; }
    public int ScanCount { get; init; }
    public string? ChecklistJson { get; init; }
    public string? Notes { get; init; }
    public bool LocationMismatch { get; init; }
    public bool OwnerMismatch { get; init; }
    public bool IsDamaged { get; init; }
    public bool HasDiscrepancy { get; init; }
    public string? ScannedByName { get; init; }
    public DateTime? ScannedAt { get; init; }
    public string? Resolution { get; init; }
    public string? ResolutionNotes { get; init; }
    public string? ResolvedByName { get; init; }
    public DateTime? ResolvedAt { get; init; }
}

public sealed class ScanOutcome
{
    /// <summary>Verified, AlreadyScanned, Duplicate, OutOfScope or Unregistered.</summary>
    public required string Outcome { get; init; }

    public long ItemId { get; init; }

    public AuditItem? Item { get; set; }
}

public sealed class AssetAuditHistoryItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string Status { get; init; }
    public required string Result { get; init; }
    public bool InScope { get; init; }
    public string? Condition { get; init; }
    public string? FoundLocationName { get; init; }
    public bool LocationMismatch { get; init; }
    public bool OwnerMismatch { get; init; }
    public bool IsDamaged { get; init; }
    public bool HasDiscrepancy { get; init; }
    public string? Resolution { get; init; }
    public DateTime? ScannedAt { get; init; }
    public string? ScannedByName { get; init; }
}

public sealed class AuditDashboard
{
    public required AuditTotals Totals { get; init; }
    public IReadOnlyList<DiscrepancyCount> Discrepancies { get; init; } = [];
    public IReadOnlyList<ActiveCampaign> Active { get; init; } = [];
}

public sealed class AuditTotals
{
    public int PlannedCount { get; init; }
    public int InProgressCount { get; init; }
    public int AwaitingReviewCount { get; init; }
    public int CompletedLast12Months { get; init; }
    public int OverdueCount { get; init; }
    public int AssetsAudited { get; init; }
    public decimal? AccuracyPercent { get; init; }
    public int NotVerifiedIn12Months { get; init; }
    public int ActiveAssets { get; init; }
}

public sealed class DiscrepancyCount
{
    public required string Kind { get; init; }
    public int Items { get; init; }
}

public sealed class ActiveCampaign
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string Status { get; init; }
    public DateTime PlannedEnd { get; init; }
    public int TotalItems { get; init; }
    public int CountedItems { get; init; }
    public int Discrepancies { get; init; }
}

// ---------- inputs to the repository ----------

public sealed record CampaignSearch(string? Search, string? Status, bool OnlyMine);

public sealed record CampaignInput(
    string Code, string Name, string ScopeType, string? ScopeCode, string? ScopeTagsJson, DateOnly PlannedStart, DateOnly PlannedEnd,
    string? Instructions, string? ChecklistJson, string? AuditorsJson, byte[]? ExpectedRowVersion);

public sealed record ScanInput(
    string ScannedCode, string? Condition, string? LocationCode, string? FoundUserName, string? Notes, string? ChecklistJson, string? Description, bool ConfirmDuplicate, bool CanManage);

public sealed record ItemResultInput(string Result, string? Condition, string? LocationCode, string? FoundUserName, string? Notes, string? ChecklistJson, bool CanManage);
