using System.Globalization;
using System.Text;
using Ams.Platform.Application.Abstractions;

namespace Ams.Platform.Application.Logs;

/// <summary>CSV layouts for the log exports. Times are UTC in ISO 8601.</summary>
public static class LogCsv
{
    public static readonly Columns<ApiLogRow> Api = new(
        ["Time (UTC)", "User", "Method", "Path", "API", "Status", "Duration ms", "Success", "Error code", "Error", "Client IP", "Correlation ID"],
        r => [Time(r.RequestAt), r.UserName, r.HttpMethod, r.Path, r.ApiName, Num(r.StatusCode), Num(r.DurationMs), Bool(r.IsSuccess), r.ErrorCode, r.ErrorMessage, r.ClientIp, r.CorrelationId]);

    public static readonly Columns<DbLogRow> Database = new(
        ["Time (UTC)", "User", "Procedure", "API", "Duration ms", "Rows", "Success", "SQL error", "Error", "Correlation ID"],
        r => [Time(r.StartedAt), r.UserName, r.ProcedureName, r.ApiIdentifier, Num(r.DurationMs), r.RowsAffected is int n ? Num(n) : null, Bool(r.IsSuccess), r.SqlErrorNumber is int e ? Num(e) : null, r.ErrorMessage, r.CorrelationId]);

    public static readonly Columns<SecurityEventRow> Security = new(
        ["Time (UTC)", "User", "Event", "Success", "Detail", "Client IP", "Browser", "Correlation ID"],
        r => [Time(r.OccurredAt), r.UserName, r.EventType, Bool(r.IsSuccess), r.Detail, r.ClientIp, r.UserAgent, r.CorrelationId]);

    public static readonly Columns<AuditRow> Audit = new(
        ["Time (UTC)", "User", "Module", "Record type", "Record", "Action", "Changed fields", "Old values", "New values", "Correlation ID"],
        r => [Time(r.ChangedAt), r.UserName, r.Module, r.EntityType, r.EntityId, r.Action, r.ChangedFields, r.OldValues, r.NewValues, r.CorrelationId]);

    /// <summary>
    /// Quotes a value when needed. Values that a spreadsheet would run as a formula (starting with = + - @ or a tab)
    /// get a leading apostrophe, so an exported log can't run anything when opened in Excel.
    /// </summary>
    public static string Escape(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        if (value[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            value = "'" + value;
        }

        return value.AsSpan().IndexOfAny(",\"\r\n") >= 0 ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : value;
    }

    private static string Time(DateTime value) => value.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    private static string Num(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Bool(bool value) => value ? "Yes" : "No";

    public sealed class Columns<T>(string[] header, Func<T, string?[]> values)
    {
        public string Header { get; } = string.Join(',', header.Select(Escape));

        public string Line(T row)
        {
            var builder = new StringBuilder();
            var cells = values(row);
            for (var i = 0; i < cells.Length; i++)
            {
                if (i > 0)
                {
                    builder.Append(',');
                }

                builder.Append(Escape(cells[i]));
            }

            return builder.ToString();
        }
    }
}
