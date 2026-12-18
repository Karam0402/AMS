using System.Globalization;
using Ams.Reporting.Domain;
using Ams.SharedKernel.Results;

namespace Ams.Reporting.Application;

public interface IReportService
{
    /// <summary>The reports the caller may run.</summary>
    Task<IReadOnlyList<ReportInfo>> CatalogAsync(CancellationToken cancellationToken);

    /// <summary>Runs a report for the screen: up to <paramref name="limit"/> rows.</summary>
    Task<Result<ReportData>> RunAsync(string key, IReadOnlyDictionary<string, string?> query, int limit, CancellationToken cancellationToken);

    /// <summary>Runs a report into a file: xlsx, pdf or csv.</summary>
    Task<Result<ReportFile>> ExportAsync(string key, string format, IReadOnlyDictionary<string, string?> query, CancellationToken cancellationToken);

    Task<Result<Overview>> OverviewAsync(CancellationToken cancellationToken);
}

public sealed class ReportService(IReportRepository repository, ICallerAccess access, IEnumerable<IReportExporter> exporters, TimeProvider clock) : IReportService
{
    private static readonly Error NotFound = Error.NotFound("REPORT_NOT_FOUND", "The report does not exist.");

    public static ReportInfo Describe(ReportDefinition r) => new(
        r.Key, r.Title, r.Module, r.Description,
        r.Parameters.Select(p => new ParameterInfo(p.Name, p.Label, p.Kind.ToString(), p.Options, p.Default)).ToList(),
        r.Columns.Select(c => new ColumnInfo(c.Key, c.Header, c.Kind.ToString(), c.Sum)).ToList());

    private async Task<bool> MayRunAsync(ReportDefinition report, CancellationToken ct)
    {
        foreach (var permission in report.Permissions)
        {
            if (await access.HasAsync(permission, ct).ConfigureAwait(false))
            {
                return true;
            }
        }

        return false;
    }

    public async Task<IReadOnlyList<ReportInfo>> CatalogAsync(CancellationToken cancellationToken)
    {
        var list = new List<ReportInfo>();
        foreach (var report in ReportCatalog.All)
        {
            if (await MayRunAsync(report, cancellationToken).ConfigureAwait(false))
            {
                list.Add(Describe(report));
            }
        }

        return list;
    }

    /// <summary>Turns query-string values into procedure parameters, and describes the filters for headers.</summary>
    public static Result<(Dictionary<string, object?> Parameters, List<string> Filters)> Bind(ReportDefinition report, IReadOnlyDictionary<string, string?> query, DateOnly today)
    {
        var parameters = new Dictionary<string, object?>(StringComparer.Ordinal);
        var filters = new List<string>();
        foreach (var p in report.Parameters)
        {
            var raw = query.TryGetValue(p.Name, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;
            if (raw is null && p.Default is not null)
            {
                raw = p.Kind == ParameterKind.Date ? ReportCatalog.ResolveDate(p.Default, today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : p.Default;
            }

            if (raw is null)
            {
                continue;
            }

            var name = char.ToUpperInvariant(p.Name[0]) + p.Name[1..];
            switch (p.Kind)
            {
                case ParameterKind.Date:
                    if (!DateOnly.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                    {
                        return Error.Validation("INVALID_DATE", $"{p.Label} must be a date (yyyy-mm-dd).", p.Name);
                    }

                    parameters[name] = date.ToDateTime(TimeOnly.MinValue);
                    break;
                case ParameterKind.Number:
                    if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) || number < 0)
                    {
                        return Error.Validation("INVALID_NUMBER", $"{p.Label} must be a whole number.", p.Name);
                    }

                    parameters[name] = number;
                    break;
                case ParameterKind.Choice:
                    if (p.Options is not null && !p.Options.Contains(raw, StringComparer.Ordinal))
                    {
                        return Error.Validation("INVALID_CHOICE", $"{p.Label} must be one of {string.Join(", ", p.Options)}.", p.Name);
                    }

                    parameters[name] = raw;
                    break;
                default:
                    if (raw.Length > 100)
                    {
                        return Error.Validation("INVALID_FILTER", $"{p.Label} is too long.", p.Name);
                    }

                    parameters[name] = raw.ToUpperInvariant();
                    break;
            }

            filters.Add($"{p.Label}: {raw}");
        }

        return (parameters, filters);
    }

    private async Task<Result<(ReportDefinition Report, IReadOnlyList<IDictionary<string, object?>> Rows, List<string> Filters, bool Truncated)>> ExecuteAsync(
        string key, IReadOnlyDictionary<string, string?> query, int limit, CancellationToken ct)
    {
        var report = ReportCatalog.Find(key);
        if (report is null || !await MayRunAsync(report, ct).ConfigureAwait(false))
        {
            return NotFound;
        }

        var bound = Bind(report, query, DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));
        if (!bound.IsSuccess)
        {
            return Result<(ReportDefinition, IReadOnlyList<IDictionary<string, object?>>, List<string>, bool)>.Failure(bound.Errors);
        }

        // One row more than the limit tells whether the result was cut.
        var rows = await repository.RunAsync(report.Procedure, bound.Value.Parameters, limit + 1, ct).ConfigureAwait(false);
        var truncated = rows.Count > limit;
        return (report, truncated ? rows.Take(limit).ToList() : rows, bound.Value.Filters, truncated);
    }

    public async Task<Result<ReportData>> RunAsync(string key, IReadOnlyDictionary<string, string?> query, int limit, CancellationToken cancellationToken)
    {
        limit = Math.Clamp(limit, 1, 2000);
        var run = await ExecuteAsync(key, query, limit, cancellationToken).ConfigureAwait(false);
        if (!run.IsSuccess)
        {
            return Result<ReportData>.Failure(run.Errors);
        }

        var (report, rows, filters, truncated) = run.Value;
        return new ReportData { Report = Describe(report), Filters = filters, Rows = rows, Truncated = truncated, Limit = limit };
    }

    public async Task<Result<ReportFile>> ExportAsync(string key, string format, IReadOnlyDictionary<string, string?> query, CancellationToken cancellationToken)
    {
        var exporter = exporters.FirstOrDefault(e => string.Equals(e.Format, format, StringComparison.OrdinalIgnoreCase));
        if (exporter is null)
        {
            return Error.Validation("INVALID_FORMAT", "Choose xlsx, pdf or csv.", "format");
        }

        var run = await ExecuteAsync(key, query, exporter.MaxRows, cancellationToken).ConfigureAwait(false);
        if (!run.IsSuccess)
        {
            return Result<ReportFile>.Failure(run.Errors);
        }

        var (report, rows, filters, truncated) = run.Value;
        var header = await repository.HeaderAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow().UtcDateTime;
        var bytes = exporter.Render(new ReportDocument(report.Title, header.OrganisationName, header.UserDisplayName, filters, now, report.Columns, rows, truncated, report.Landscape,
            header.LogoContent is { Length: > 0 } && header.LogoContentType is not null ? new ReportLogo(header.LogoContentType, header.LogoContent) : null));
        var name = $"{report.Key}-{now:yyyyMMdd-HHmm}.{exporter.Format}";
        return new ReportFile(bytes, exporter.ContentType, name);
    }

    public async Task<Result<Overview>> OverviewAsync(CancellationToken cancellationToken) =>
        await repository.OverviewAsync(cancellationToken).ConfigureAwait(false);
}
