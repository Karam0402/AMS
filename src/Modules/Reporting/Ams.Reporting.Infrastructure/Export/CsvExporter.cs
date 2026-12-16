using System.Text;
using Ams.Reporting.Application;

namespace Ams.Reporting.Infrastructure.Export;

/// <summary>UTF-8 CSV with a byte-order mark so Excel opens accented names correctly. Cells starting with = + - @ are quoted with a leading apostrophe against formula injection.</summary>
internal sealed class CsvExporter : IReportExporter
{
    public string Format => "csv";

    public string ContentType => "text/csv; charset=utf-8";

    public int MaxRows => 100_000;

    public byte[] Render(ReportDocument document)
    {
        var sb = new StringBuilder();
        sb.AppendJoin(',', document.Columns.Select(c => Escape(c.Header))).Append("\r\n");
        foreach (var row in document.Rows)
        {
            sb.AppendJoin(',', document.Columns.Select(c => Escape(Cells.Text(Cells.Value(row, c), c.Kind)))).Append("\r\n");
        }

        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(sb.ToString())];
    }

    private static string Escape(string value)
    {
        if (value.Length > 0 && "=+-@\t\r".Contains(value[0], StringComparison.Ordinal) && !decimal.TryParse(value, out _))
        {
            value = "'" + value;
        }

        return value.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : value;
    }
}
