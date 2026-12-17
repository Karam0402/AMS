using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Ams.IntegrationTests;

/// <summary>Phase 7: report catalog, running reports, Excel/PDF/CSV export and the home dashboard.</summary>
[Collection(ApiCollection.Name)]
public class ReportingTests(AmsApiFixture fixture)
{
    private async Task<HttpClient> SignInAsync(string user = "admin", string? password = null)
    {
        var client = fixture.Factory.CreateClient();
        return client.WithToken((await client.SignInAsync("REPORTS", user, password ?? AmsApiFixture.AdminPassword)).Access);
    }

    private static async Task<JsonElement> DataAsync(HttpResponseMessage response)
    {
        var body = await response.ReadEnvelopeAsync();
        Assert.True(response.IsSuccessStatusCode, body.ToString());
        return body.GetProperty("data");
    }

    private static async Task<string> SeedAsync(HttpClient c)
    {
        var p = "R" + Guid.NewGuid().ToString("N")[..5].ToUpperInvariant();
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/asset/categories/{p}C", new { name = "Report cat " + p, isActive = true }));
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/locations/{p}L", new { name = "Room " + p, locationType = "Building", isActive = true }));
        for (var i = 0; i < 3; i++)
        {
            await DataAsync(await c.PostAsJsonAsync("/api/v1/asset/assets", new
            {
                name = $"=HYPERLINK(\"x\") chair {i} {p}",
                categoryCode = p + "C",
                locationCode = p + "L",
                purchaseCost = 100m * (i + 1),
                purchaseDate = DateTime.UtcNow.ToString("yyyy-MM-dd"),
                warrantyExpiry = DateTime.UtcNow.AddDays(20 + i).ToString("yyyy-MM-dd"),
            }));
        }

        return p;
    }

    [Fact]
    public async Task Reports_run_with_filters_and_export_to_excel_pdf_and_csv()
    {
        var admin = await SignInAsync();
        var p = await SeedAsync(admin);

        var catalog = await DataAsync(await admin.GetAsync("/api/v1/reports"));
        Assert.Contains(catalog.EnumerateArray(), r => r.GetProperty("key").GetString() == "asset-register");
        Assert.Equal(10, catalog.GetArrayLength());

        var run = await DataAsync(await admin.GetAsync($"/api/v1/reports/asset-register?categoryCode={p}C"));
        Assert.Equal(3, run.GetProperty("rows").GetArrayLength());
        Assert.False(run.GetProperty("truncated").GetBoolean());
        Assert.Contains($"Category: {p}C", run.GetProperty("filters").EnumerateArray().Select(f => f.GetString()));

        var limited = await DataAsync(await admin.GetAsync($"/api/v1/reports/asset-register?categoryCode={p}C&limit=2"));
        Assert.True(limited.GetProperty("truncated").GetBoolean());

        var summary = await DataAsync(await admin.GetAsync($"/api/v1/reports/asset-summary?categoryCode={p}C&groupBy=Category"));
        Assert.Equal(600m, summary.GetProperty("rows")[0].GetProperty("PurchaseValue").GetDecimal());
        var warranty = await DataAsync(await admin.GetAsync($"/api/v1/reports/warranty-expiry?categoryCode={p}C&days=21"));
        Assert.Equal(2, warranty.GetProperty("rows").GetArrayLength());

        var xlsx = await admin.GetAsync($"/api/v1/reports/asset-register/export?format=xlsx&categoryCode={p}C");
        Assert.Equal(HttpStatusCode.OK, xlsx.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", xlsx.Content.Headers.ContentType!.MediaType);
        var xlsxBytes = await xlsx.Content.ReadAsByteArrayAsync();
        Assert.Equal((byte)'P', xlsxBytes[0]);
        Assert.Equal((byte)'K', xlsxBytes[1]);

        var pdf = await admin.GetAsync($"/api/v1/reports/asset-summary/export?format=pdf&categoryCode={p}C");
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString((await pdf.Content.ReadAsByteArrayAsync())[..4]));

        var csv = await admin.GetAsync($"/api/v1/reports/asset-register/export?format=csv&categoryCode={p}C");
        var text = Encoding.UTF8.GetString(await csv.Content.ReadAsByteArrayAsync());
        Assert.Contains("Tag,Name,Category", text, StringComparison.Ordinal);
        Assert.Contains("'=HYPERLINK", text, StringComparison.Ordinal); // formula injection neutralised
        Assert.Equal(4, text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
    }

    [Fact]
    public async Task Bad_filters_and_formats_are_rejected_and_reports_follow_module_permissions()
    {
        var admin = await SignInAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/v1/reports/tickets?fromDate=31-12-2026")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/v1/reports/asset-register?status=Sold")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/v1/reports/asset-register/export?format=docx")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/v1/reports/nope")).StatusCode);
        foreach (var key in new[] { "asset-movements", "disposals", "work-orders", "maintenance-cost", "tickets", "sla-compliance", "audit-discrepancies" })
        {
            await DataAsync(await admin.GetAsync($"/api/v1/reports/{key}"));
        }

        var name = "u" + Guid.NewGuid().ToString("N")[..8];
        await fixture.CreateUserWithPermissionsAsync(fixture.Reports.TenantId, name, AmsApiFixture.ReaderPassword, "Reporting.Reports.View", "Ticket.Tickets.Read");
        var desk = await SignInAsync(name, AmsApiFixture.ReaderPassword);
        var catalog = await DataAsync(await desk.GetAsync("/api/v1/reports"));
        Assert.Equal(new[] { "tickets", "sla-compliance" }, catalog.EnumerateArray().Select(r => r.GetProperty("key").GetString()!).ToArray());
        Assert.Equal(HttpStatusCode.NotFound, (await desk.GetAsync("/api/v1/reports/asset-register")).StatusCode);

        var noReports = "u" + Guid.NewGuid().ToString("N")[..8];
        await fixture.CreateUserWithPermissionsAsync(fixture.Reports.TenantId, noReports, AmsApiFixture.ReaderPassword, "Asset.Assets.Read");
        Assert.Equal(HttpStatusCode.Forbidden, (await (await SignInAsync(noReports, AmsApiFixture.ReaderPassword)).GetAsync("/api/v1/reports")).StatusCode);
    }

    [Fact]
    public async Task Overview_counts_assets_and_has_twelve_months()
    {
        var admin = await SignInAsync();
        await SeedAsync(admin);
        var overview = await DataAsync(await admin.GetAsync("/api/v1/reports/overview"));
        Assert.True(overview.GetProperty("totals").GetProperty("totalAssets").GetInt32() >= 3);
        Assert.True(overview.GetProperty("totals").GetProperty("warrantyExpiring30").GetInt32() >= 3);
        Assert.Equal(12, overview.GetProperty("months").GetArrayLength());
        Assert.True(overview.GetProperty("months")[11].GetProperty("assetsAdded").GetInt32() >= 3);
    }
}
