using Ams.Reporting.Domain;

namespace Ams.Reporting.Application;

/// <summary>A report as listed on the reports page.</summary>
public sealed record ReportInfo(string Key, string Title, string Module, string Description, IReadOnlyList<ParameterInfo> Parameters, IReadOnlyList<ColumnInfo> Columns);

public sealed record ParameterInfo(string Name, string Label, string Kind, IReadOnlyList<string>? Options, string? Default);

public sealed record ColumnInfo(string Key, string Header, string Kind, bool Sum);

/// <summary>Rows of a report (each row keyed by column key), the filters applied, and whether rows were cut at the limit.</summary>
public sealed class ReportData
{
    public required ReportInfo Report { get; init; }
    public required IReadOnlyList<string> Filters { get; init; }
    public required IReadOnlyList<IDictionary<string, object?>> Rows { get; init; }
    public bool Truncated { get; init; }
    public int Limit { get; init; }
}

/// <summary>Everything an exporter needs to render a report.</summary>
public sealed record ReportDocument(
    string Title,
    string Organisation,
    string? PreparedBy,
    IReadOnlyList<string> Filters,
    DateTime GeneratedAtUtc,
    IReadOnlyList<ReportColumn> Columns,
    IReadOnlyList<IDictionary<string, object?>> Rows,
    bool Truncated,
    bool Landscape,
    ReportLogo? Logo = null);

/// <summary>The company logo for a report header: PNG, JPEG or SVG bytes.</summary>
public sealed record ReportLogo(string ContentType, byte[] Content);

public sealed record ReportFile(byte[] Content, string ContentType, string FileName);

public sealed record ReportHeader(string OrganisationName, string? UserDisplayName, string? LogoContentType = null, byte[]? LogoContent = null);

public interface IReportRepository
{
    Task<IReadOnlyList<IDictionary<string, object?>>> RunAsync(string procedure, IReadOnlyDictionary<string, object?> parameters, int maxRows, CancellationToken cancellationToken);

    Task<ReportHeader> HeaderAsync(CancellationToken cancellationToken);

    Task<Overview> OverviewAsync(CancellationToken cancellationToken);
}

public interface IReportExporter
{
    /// <summary>xlsx, pdf or csv.</summary>
    string Format { get; }

    string ContentType { get; }

    /// <summary>Most rows this format writes.</summary>
    int MaxRows { get; }

    byte[] Render(ReportDocument document);
}

public sealed class Overview
{
    public required OverviewTotals Totals { get; init; }
    public IReadOnlyList<StatusCount> ByStatus { get; init; } = [];
    public IReadOnlyList<CategoryCount> ByCategory { get; init; } = [];
    public IReadOnlyList<OverviewMonth> Months { get; init; } = [];
}

public sealed class OverviewTotals
{
    public int TotalAssets { get; init; }
    public int Allocated { get; init; }
    public int InStore { get; init; }
    public int InRepair { get; init; }
    public int Lost { get; init; }
    public decimal AssetValue { get; init; }
    public int WarrantyExpiring30 { get; init; }
    public int NewAssets30 { get; init; }
    public int OpenWorkOrders { get; init; }
    public int OverdueWorkOrders { get; init; }
    public decimal MaintenanceCostThisMonth { get; init; }
    public int OpenTickets { get; init; }
    public int BreachedTickets { get; init; }
    public int ActiveAudits { get; init; }
    public decimal? AuditAccuracyPercent { get; init; }
}

public sealed class StatusCount
{
    public required string Status { get; init; }
    public int Assets { get; init; }
}

public sealed class CategoryCount
{
    public required string Category { get; init; }
    public int Assets { get; init; }
    public decimal Value { get; init; }
}

public sealed class OverviewMonth
{
    public required string Month { get; init; }
    public int AssetsAdded { get; init; }
    public decimal MaintenanceCost { get; init; }
    public int TicketsRaised { get; init; }
    public int TicketsResolved { get; init; }
}
