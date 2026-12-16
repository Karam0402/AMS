using System.Globalization;
using Ams.Reporting.Application;
using Ams.Reporting.Domain;

namespace Ams.Reporting.Infrastructure.Export;

/// <summary>How a value is written as text in CSV and PDF.</summary>
internal static class Cells
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static object? Value(IDictionary<string, object?> row, ReportColumn column) =>
        row.TryGetValue(column.Key, out var v) && v is not DBNull ? v : null;

    public static string Text(object? value, ColumnKind kind) => value switch
    {
        null => "",
        DateTime d when kind == ColumnKind.Date => d.ToString("yyyy-MM-dd", Invariant),
        DateTime d => d.ToString("yyyy-MM-dd HH:mm", Invariant),
        DateOnly d => d.ToString("yyyy-MM-dd", Invariant),
        bool b => b ? "Yes" : "No",
        decimal m when kind == ColumnKind.Money => m.ToString("#,##0.00", Invariant),
        decimal p when kind == ColumnKind.Percent => p.ToString("0.0", Invariant) + "%",
        decimal x => x.ToString("#,##0.##", Invariant),
        int or long or short => Convert.ToInt64(value, Invariant).ToString("#,##0", Invariant),
        IFormattable f => f.ToString(null, Invariant),
        _ => value.ToString() ?? "",
    };

    public static decimal? Number(object? value) => value switch
    {
        null => null,
        decimal d => d,
        int or long or short or double or float => Convert.ToDecimal(value, Invariant),
        _ => null,
    };

    public static bool IsNumeric(ColumnKind kind) => kind is ColumnKind.Money or ColumnKind.Number or ColumnKind.Decimal or ColumnKind.Percent;

    /// <summary>Totals of the columns marked Sum, keyed by column key.</summary>
    public static Dictionary<string, decimal> Totals(ReportDocument d) =>
        d.Columns.Where(c => c.Sum).ToDictionary(c => c.Key, c => d.Rows.Sum(r => Number(Value(r, c)) ?? 0m));
}
