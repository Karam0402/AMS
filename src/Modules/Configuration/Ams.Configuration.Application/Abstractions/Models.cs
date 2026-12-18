using System.Text.Json.Nodes;
using Ams.Configuration.Domain.Forms;

namespace Ams.Configuration.Application.Abstractions;

public sealed class FieldTypeInfo
{
    public string Code { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string DataType { get; init; } = string.Empty;
    public int SortOrder { get; init; }
}

public sealed class FormSummary
{
    public string Code { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public string Module { get; init; } = string.Empty;
    public int? PublishedVersionNo { get; init; }
    public bool IsActive { get; init; }
    public bool HasDraft { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime ModifiedAt { get; init; }
}

public sealed class VersionSummary
{
    public int VersionNo { get; init; }
    public string Status { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
    public long? CreatedBy { get; init; }
    public DateTime ModifiedAt { get; init; }
    public DateTime? PublishedAt { get; init; }
    public long? PublishedBy { get; init; }
}

public sealed record FormDetails(FormSummary Form, IReadOnlyList<VersionSummary> Versions);

/// <summary>A form version with its full definition. RowVersion (base64) is sent back when saving or publishing a draft.</summary>
public sealed record FormVersionDefinition(
    string FormCode,
    string FormName,
    string? FormDescription,
    string Module,
    int VersionNo,
    string Status,
    FormDefinition Definition,
    string RowVersion,
    DateTime? PublishedAt);

public enum VersionSelector
{
    Published,
    Draft,
    Number,
}

public sealed record DraftSaved(int VersionNo, string RowVersion);

public sealed record PublishedVersion(int VersionNo, DateTime PublishedAt);

public sealed class LookupListSummary
{
    public string Code { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public bool IsActive { get; init; }
    public int ItemCount { get; init; }

    /// <summary>True for the SYS_ master-data lists (locations, departments, asset categories), which are read-only here.</summary>
    public bool IsSystem { get; init; }
}

public sealed class LookupItem
{
    public string Code { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public int SortOrder { get; init; }
    public bool IsActive { get; init; } = true;

    /// <summary>Where the item sits in its master tree (parent path), for master-data lists only.</summary>
    public string? Hint { get; init; }
}

/// <summary>
/// A dropdown list and its items. When ServerSearch is true the list is too large to send whole (locations,
/// departments): Items then holds only the matches of the query (search term or codes), at most Top.
/// </summary>
public sealed record LookupListDetails(string Code, string Name, bool IsActive, IReadOnlyList<LookupItem> Items, bool IsSystem = false, bool ServerSearch = false);

/// <summary>Narrows a list's items: Search (name or code), Codes (exact codes, e.g. to show saved values or to validate), Top.</summary>
public sealed record LookupQuery(string? Search = null, IReadOnlyCollection<string>? Codes = null, int? Top = null)
{
    public static readonly LookupQuery None = new();
}

/// <summary>A record captured through a form. RowVersion (base64) is sent back when updating or deleting.</summary>
public sealed record FormRecord(
    Guid Id,
    string RecordNo,
    string FormCode,
    int FormVersionNo,
    JsonObject Data,
    DateTime CreatedAt,
    long? CreatedBy,
    string? CreatedByName,
    DateTime? ModifiedAt,
    long? ModifiedBy,
    string? ModifiedByName,
    string RowVersion);

public sealed record FormRecordChange(
    string ChangeType,
    int FormVersionNo,
    JsonObject? OldData,
    JsonObject? NewData,
    long? ChangedBy,
    string? ChangedByName,
    DateTime ChangedAt,
    string? CorrelationId);

public sealed class EndpointSummary
{
    public string Code { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public int? PublishedVersionNo { get; init; }
    public bool IsActive { get; init; }
    public bool HasDraft { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime ModifiedAt { get; init; }
}

public sealed record EndpointDetails(EndpointSummary Endpoint, IReadOnlyList<VersionSummary> Versions);

/// <summary>An endpoint version with its definition. RowVersion (base64) is sent back when saving or publishing a draft.</summary>
public sealed record EndpointVersionDefinition(
    string EndpointCode,
    string Name,
    string? Description,
    bool IsActive,
    int VersionNo,
    string Status,
    Ams.Configuration.Domain.Endpoints.EndpointDefinition Definition,
    string RowVersion,
    DateTime? PublishedAt);

/// <summary>What a dynamic endpoint returned: a row, a list of rows, a page of rows, or nothing.</summary>
public sealed record DynamicResult(object? Data, Ams.SharedKernel.Api.PageInfo? Page, bool Found = true);
