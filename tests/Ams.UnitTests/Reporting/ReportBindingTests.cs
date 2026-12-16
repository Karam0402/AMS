using Ams.Reporting.Application;
using Ams.Reporting.Domain;

namespace Ams.UnitTests.Reporting;

public class ReportBindingTests
{
    private static readonly DateOnly Today = new(2026, 12, 16);

    [Theory]
    [InlineData("today", "2026-12-16")]
    [InlineData("-30d", "2026-11-16")]
    [InlineData("-3m", "2026-09-16")]
    [InlineData("-1y", "2025-12-16")]
    public void Relative_defaults_resolve_from_today(string text, string expected) =>
        Assert.Equal(DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), ReportCatalog.ResolveDate(text, Today));

    [Fact]
    public void Defaults_apply_and_filters_are_described()
    {
        var report = ReportCatalog.Find("work-orders")!;
        var bound = ReportService.Bind(report, new Dictionary<string, string?> { ["locationCode"] = "hq", ["status"] = "Active" }, Today);
        Assert.True(bound.IsSuccess);
        Assert.Equal(new DateTime(2026, 9, 16), bound.Value.Parameters["FromDate"]);
        Assert.Equal(new DateTime(2026, 12, 16), bound.Value.Parameters["ToDate"]);
        Assert.Equal("HQ", bound.Value.Parameters["LocationCode"]);
        Assert.Contains("Status: Active", bound.Value.Filters);
    }

    [Theory]
    [InlineData("tickets", "fromDate", "16/12/2026", "INVALID_DATE")]
    [InlineData("warranty-expiry", "days", "-5", "INVALID_NUMBER")]
    [InlineData("asset-summary", "groupBy", "Vendor", "INVALID_CHOICE")]
    public void Bad_values_are_rejected(string key, string name, string value, string code)
    {
        var bound = ReportService.Bind(ReportCatalog.Find(key)!, new Dictionary<string, string?> { [name] = value }, Today);
        Assert.False(bound.IsSuccess);
        Assert.Equal(code, bound.FirstError.Code);
    }

    [Fact]
    public void Every_report_has_unique_column_keys_and_a_procedure()
    {
        foreach (var r in ReportCatalog.All)
        {
            Assert.StartsWith("Reporting.usp_", r.Procedure, StringComparison.Ordinal);
            Assert.Equal(r.Columns.Count, r.Columns.Select(c => c.Key).Distinct().Count());
            Assert.NotEmpty(r.Permissions);
        }
    }
}
