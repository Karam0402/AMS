namespace Ams.Platform.Application.Abstractions;

/// <summary>The two tree masters. Organisations are a flat list and have their own calls.</summary>
public enum TreeMaster
{
    Department,
    Location,
}

/// <summary>One node of a department or location tree. LocationType and Address are null for departments.</summary>
public sealed class TreeNode
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public int Depth { get; init; }
    public bool IsActive { get; init; }
    public string? LocationType { get; init; }
    public string? Address { get; init; }
    public bool HasChildren { get; init; }

    /// <summary>Search results only: codes from the top of the tree down to the parent, separated by "/".</summary>
    public string? ParentPath { get; init; }
}

public sealed class TreeNodeDetails
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public int Depth { get; init; }
    public bool IsActive { get; init; }
    public string? LocationType { get; init; }
    public string? Address { get; init; }
    public string? ParentCode { get; init; }
    public string? ParentName { get; init; }
    public string? OrganizationCode { get; init; }
    public string? OrganizationName { get; init; }
    public string? ExtraJson { get; init; }
    public bool HasChildren { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? ModifiedAt { get; init; }
    public required string RowVersion { get; init; }
}

public sealed record TreeNodeChanges(
    string Name,
    string? ParentCode,
    string? OrganizationCode,
    string? LocationType,
    string? Address,
    bool IsActive,
    string? ExtraJson);

public sealed class OrganizationItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public bool IsActive { get; init; }
    public string? ExtraJson { get; init; }
    public int DepartmentCount { get; init; }
    public int LocationCount { get; init; }
    public required string RowVersion { get; init; }
}

/// <summary>A fixed status type (Allotted, Unallotted, Discarded). These cannot be added or changed.</summary>
public sealed class StatusTypeItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public int SortOrder { get; init; }
    public int StatusCount { get; init; }
}

/// <summary>An organisation's status. CategoryCodes empty: the status applies to every category.</summary>
public sealed class StatusItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public string? ParentCode { get; init; }
    public string? ParentName { get; init; }
    public required string StatusTypeCode { get; init; }
    public required string StatusTypeName { get; init; }
    public string? Description { get; init; }
    public int SortOrder { get; init; }
    public bool IsActive { get; init; }
    public IReadOnlyList<string> CategoryCodes { get; init; } = [];
    public string? ChangedBy { get; init; }
    public DateTime? ChangedAt { get; init; }
    public required string RowVersion { get; init; }
}

/// <summary>One row of the location or department table view.</summary>
public sealed class TreeTableRow
{
    public string Code { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? ParentCode { get; init; }
    public string? ParentName { get; init; }
    public int Depth { get; init; }
    public bool IsActive { get; init; }
    public string? LocationType { get; init; }
    public string? Address { get; init; }
    public bool HasChildren { get; init; }
    public string? ChangedBy { get; init; }
    public DateTime? ChangedAt { get; init; }
}

public sealed record ImportRow(string? Code, string? Name, string? ParentCode, string? LocationType, string? Address);

public sealed record ImportProblem(int RowNo, string? Code, string Message);

public sealed record ImportResult(int Inserted, int Updated, bool Saved, IReadOnlyList<ImportProblem> Problems);

public sealed record MasterFormLink(string MasterType, string FormCode, string? FormName, int? PublishedVersionNo);

public sealed class TenantSummary
{
    public int TenantId { get; init; }
    public required string Code { get; init; }
    public required string Name { get; init; }

    /// <summary>1 active, 2 suspended, 3 closed.</summary>
    public byte Status { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? ModifiedAt { get; init; }
    public TenantUsage? Usage { get; set; }
}

public sealed class TenantUsage
{
    public long ActiveUsers { get; init; }
    public long Departments { get; init; }
    public long Locations { get; init; }
    public long FormRecords { get; init; }
    public DateTime? LastSignInAt { get; init; }
}

/// <summary>A brand (make) that asset models belong to. Flat (no parent/child).</summary>
public sealed class BrandItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public string? Description { get; init; }
    public bool IsActive { get; init; }
    public int ModelCount { get; init; }
    public string? ChangedBy { get; init; }
    public DateTime? ChangedAt { get; init; }

    /// <summary>The row version as SQL Server returns it; clients see <see cref="RowVersion"/>.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public byte[] RowVer { get; init; } = [];

    public string RowVersion => Ams.SharedKernel.Api.RowVersion.Encode(RowVer);
}

/// <summary>An asset condition (New, Good, Damaged ...). Flat, in display order. IsDamaged: audits report it as damaged.</summary>
public sealed class ConditionItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public string? Description { get; init; }
    public bool IsDamaged { get; init; }
    public int SortOrder { get; init; }
    public bool IsActive { get; init; }
    public int AssetCount { get; init; }
    public string? ChangedBy { get; init; }
    public DateTime? ChangedAt { get; init; }

    /// <summary>The row version as SQL Server returns it; clients see <see cref="RowVersion"/>.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public byte[] RowVer { get; init; } = [];

    public string RowVersion => Ams.SharedKernel.Api.RowVersion.Encode(RowVer);
}

/// <summary>An asset model, optionally of one brand and one category. Flat (no parent/child).</summary>
public sealed class ModelItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public string? CategoryCode { get; init; }
    public string? CategoryName { get; init; }
    public string? BrandCode { get; init; }
    public string? BrandName { get; init; }
    public string? ModelNumber { get; init; }
    public string? Description { get; init; }
    public bool IsActive { get; init; }
    public string? ChangedBy { get; init; }
    public DateTime? ChangedAt { get; init; }

    /// <summary>The row version as SQL Server returns it; clients see <see cref="RowVersion"/>.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public byte[] RowVer { get; init; } = [];

    public string RowVersion => Ams.SharedKernel.Api.RowVersion.Encode(RowVer);
}

public sealed class TaxGroupItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public bool IsActive { get; init; }
    public int RateCount { get; init; }
    public string? ChangedBy { get; init; }
    public DateTime? ChangedAt { get; init; }

    /// <summary>The row version as SQL Server returns it; clients see <see cref="RowVersion"/>.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public byte[] RowVer { get; init; } = [];

    public string RowVersion => Ams.SharedKernel.Api.RowVersion.Encode(RowVer);
}

public sealed class TaxRateItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public decimal RatePercent { get; init; }
    public required string TaxGroupCode { get; init; }
    public required string TaxGroupName { get; init; }
    public bool IsActive { get; init; }
    public string? ChangedBy { get; init; }
    public DateTime? ChangedAt { get; init; }

    /// <summary>The row version as SQL Server returns it; clients see <see cref="RowVersion"/>.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public byte[] RowVer { get; init; } = [];

    public string RowVersion => Ams.SharedKernel.Api.RowVersion.Encode(RowVer);
}

public sealed class LabelTemplateItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string SourceType { get; init; }
    public string? FormCode { get; init; }
    public required string Unit { get; init; }
    public decimal Width { get; init; }
    public decimal Height { get; init; }
    public string? LayoutJson { get; init; }
    public string? DesignJson { get; init; }
    public bool IsDefault { get; init; }
    public bool IsActive { get; init; }
    public string? ChangedBy { get; init; }
    public DateTime? ChangedAt { get; init; }

    /// <summary>The row version as SQL Server returns it; clients see <see cref="RowVersion"/>.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public byte[] RowVer { get; init; } = [];

    public string RowVersion => Ams.SharedKernel.Api.RowVersion.Encode(RowVer);
}
