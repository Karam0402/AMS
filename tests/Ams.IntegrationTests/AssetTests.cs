using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Ams.IntegrationTests;

/// <summary>Phase 4: asset masters, the register, the lifecycle, history and attachments.</summary>
[Collection(ApiCollection.Name)]
public class AssetTests(AmsApiFixture fixture)
{
    private async Task<HttpClient> SignInAsync(string tenant = "ASSETS")
    {
        var client = fixture.Factory.CreateClient();
        return client.WithToken((await client.SignInAsync(tenant, "admin", AmsApiFixture.AdminPassword)).Access);
    }

    private static async Task<JsonElement> DataAsync(HttpResponseMessage response)
    {
        var body = await response.ReadEnvelopeAsync();
        Assert.True(response.IsSuccessStatusCode, body.ToString());
        return body.GetProperty("data");
    }

    private static async Task<string> ErrorCodeAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.ReadEnvelopeAsync();
        Assert.True(expected == response.StatusCode, $"{response.StatusCode}: {body}");
        return body.GetProperty("errors")[0].GetProperty("code").GetString()!;
    }

    private static string Prefix() => "T" + Guid.NewGuid().ToString("N")[..5].ToUpperInvariant();

    /// <summary>A category, a type and a vendor with codes that start with <paramref name="p"/>.</summary>
    private static async Task MastersAsync(HttpClient c, string p)
    {
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/asset/categories/{p}IT", new { name = "IT " + p, isActive = true, usefulLifeMonths = 36 }));
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/asset/categories/{p}LAP", new { name = "Laptops " + p, parentCode = p + "IT", isActive = true }));
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/asset/types/{p}NB", new { name = "Notebook " + p, categoryCode = p + "LAP", isActive = true }));
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/asset/vendors/{p}V", new { name = "Vendor " + p, email = "sales@example.com", isActive = true }));
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/locations/{p}HQ", new { name = "HQ " + p, locationType = "Building", isActive = true }));
    }

    private static async Task<JsonElement> RegisterAsync(HttpClient c, string p, string? serial = null, string? tag = null) =>
        await DataAsync(await c.PostAsJsonAsync("/api/v1/asset/assets", new
        {
            assetTag = tag,
            name = "Laptop " + p,
            categoryCode = p + "LAP",
            locationCode = p + "HQ",
            serialNumber = serial ?? "SN-" + Guid.NewGuid().ToString("N")[..10],
            vendorCode = p + "V",
            purchaseDate = "2026-01-15",
            purchaseCost = 1250.50m,
            capitalizationPrice = 1250.50m,
            depreciationPercent = 25m,
            latitude = 28.6139m,
            longitude = 77.2090m,
            warrantyStart = "2026-01-15",
            warrantyExpiry = DateTime.UtcNow.AddDays(20).ToString("yyyy-MM-dd"),
        }));

    [Fact]
    public async Task Masters_are_saved_listed_and_protected_by_row_version()
    {
        var c = await SignInAsync();
        var p = Prefix();
        await MastersAsync(c, p);

        var categories = await DataAsync(await c.GetAsync("/api/v1/asset/categories"));
        var laptops = categories.EnumerateArray().Single(x => x.GetProperty("code").GetString() == p + "LAP");
        Assert.Equal(p + "IT", laptops.GetProperty("parentCode").GetString());
        Assert.False(laptops.TryGetProperty("rowVer", out _));
        var rowVersion = laptops.GetProperty("rowVersion").GetString();
        Assert.False(string.IsNullOrEmpty(rowVersion));

        var changed = await DataAsync(await c.PutAsJsonAsync($"/api/v1/asset/categories/{p}LAP", new { name = "Notebooks " + p, parentCode = p + "IT", isActive = true, rowVersion }));
        Assert.False(changed.GetProperty("created").GetBoolean());

        // The old row version is stale now.
        var stale = await c.PutAsJsonAsync($"/api/v1/asset/categories/{p}LAP", new { name = "Again " + p, parentCode = p + "IT", isActive = true, rowVersion });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        var types = await DataAsync(await c.GetAsync("/api/v1/asset/types"));
        Assert.Contains(types.EnumerateArray(), t => t.GetProperty("code").GetString() == p + "NB" && t.GetProperty("categoryCode").GetString() == p + "LAP");

        var vendors = await DataAsync(await c.GetAsync($"/api/v1/asset/vendors?search={p}"));
        Assert.Equal(1, vendors.GetProperty("total").GetInt64());
    }

    [Fact]
    public async Task An_asset_is_registered_with_a_generated_tag_and_found_by_search()
    {
        var c = await SignInAsync();
        var p = Prefix();
        await MastersAsync(c, p);
        var serial = "SN-" + p;

        var asset = await RegisterAsync(c, p, serial);
        var tag = asset.GetProperty("assetTag").GetString()!;
        Assert.Matches("^AST-\\d{4}-\\d{5}$", tag); // the tenant's ASSET number sequence
        Assert.Equal("InStore", asset.GetProperty("status").GetString());
        Assert.Equal(p + "LAP", asset.GetProperty("categoryCode").GetString());
        Assert.Contains("Allocate", asset.GetProperty("allowedActions").EnumerateArray().Select(a => a.GetString()));
        Assert.Equal("INSTORE", asset.GetProperty("statusCode").GetString());
        Assert.Equal(25m, asset.GetProperty("depreciationPercent").GetDecimal());
        Assert.Equal(p + "HQ", asset.GetProperty("locationCode").GetString());

        // Serial numbers are unique within the tenant.
        var duplicate = await c.PostAsJsonAsync("/api/v1/asset/assets", new { name = "Copy", categoryCode = p + "LAP", locationCode = p + "HQ", serialNumber = serial });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        // A chosen tag works too.
        var own = await RegisterAsync(c, p, tag: p + "-001");
        Assert.Equal(p + "-001", own.GetProperty("assetTag").GetString());

        var bySerial = await DataAsync(await c.GetAsync($"/api/v1/asset/assets?search={serial}"));
        Assert.Equal(tag, Assert.Single(bySerial.GetProperty("items").EnumerateArray()).GetProperty("assetTag").GetString());

        // The category filter includes sub-categories.
        var byCategory = await DataAsync(await c.GetAsync($"/api/v1/asset/assets?categoryCode={p}IT"));
        Assert.Equal(2, byCategory.GetProperty("total").GetInt64());

        var expiring = await DataAsync(await c.GetAsync($"/api/v1/asset/assets?categoryCode={p}IT&warrantyWithinDays=30"));
        Assert.Equal(2, expiring.GetProperty("total").GetInt64());
        var notYet = await DataAsync(await c.GetAsync($"/api/v1/asset/assets?categoryCode={p}IT&warrantyWithinDays=5"));
        Assert.Equal(0, notYet.GetProperty("total").GetInt64());
    }

    [Fact]
    public async Task The_lifecycle_moves_an_asset_and_records_its_history()
    {
        var c = await SignInAsync();
        var p = Prefix();
        await MastersAsync(c, p);
        var tag = (await RegisterAsync(c, p)).GetProperty("assetTag").GetString()!;

        // Return is not possible while the asset is in store.
        Assert.Equal("INVALID_TRANSITION", await ErrorCodeAsync(await c.PostAsJsonAsync($"/api/v1/asset/assets/{tag}/return", new { }), HttpStatusCode.Conflict));

        var allocated = await DataAsync(await c.PostAsJsonAsync($"/api/v1/asset/assets/{tag}/allocate", new { userName = "admin", locationCode = p + "HQ", remarks = "New joiner" }));
        Assert.Equal("Allocated", allocated.GetProperty("status").GetString());
        Assert.Equal("admin", allocated.GetProperty("assignedUserName").GetString());
        Assert.Equal(p + "HQ", allocated.GetProperty("locationCode").GetString());

        // Transferring to an unknown person fails in SQL with a clear code.
        Assert.Equal("UNKNOWN_USER", await ErrorCodeAsync(await c.PostAsJsonAsync($"/api/v1/asset/assets/{tag}/transfer", new { userName = "nobody-" + p }), HttpStatusCode.BadRequest));

        var repair = await DataAsync(await c.PostAsJsonAsync($"/api/v1/asset/assets/{tag}/return", new { condition = "Damaged" }));
        Assert.Equal("InStore", repair.GetProperty("status").GetString());
        Assert.Equal("Damaged", repair.GetProperty("condition").GetString());
        Assert.True(repair.GetProperty("assignedUserName").ValueKind == JsonValueKind.Null);

        var inRepair = await DataAsync(await c.PostAsJsonAsync($"/api/v1/asset/assets/{tag}/status", new { status = "InRepair", rowVersion = repair.GetProperty("rowVersion").GetString() }));
        Assert.Equal("InRepair", inRepair.GetProperty("status").GetString());

        // A stale row version is refused.
        var stale = await c.PostAsJsonAsync($"/api/v1/asset/assets/{tag}/status", new { status = "InStore", rowVersion = repair.GetProperty("rowVersion").GetString() });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        var disposed = await DataAsync(await c.PostAsJsonAsync($"/api/v1/asset/assets/{tag}/dispose", new { disposalMethod = "Scrapped", disposalValue = 0m }));
        Assert.Equal("Disposed", disposed.GetProperty("status").GetString());
        Assert.Empty(disposed.GetProperty("allowedActions").EnumerateArray());

        // Nothing moves after disposal.
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync($"/api/v1/asset/assets/{tag}/allocate", new { userName = "admin" })).StatusCode);

        var history = await DataAsync(await c.GetAsync($"/api/v1/asset/assets/{tag}/history"));
        var types = history.EnumerateArray().Select(m => m.GetProperty("movementType").GetString()).ToList();
        Assert.Equal(["Dispose", "StatusChange", "Return", "Allocate", "Register"], types);
        Assert.Equal("New joiner", history[3].GetProperty("remarks").GetString());

        var audit = await DataAsync(await c.GetAsync($"/api/v1/platform/audit/history?module=Asset&entityType=Asset&entityId={tag}"));
        Assert.True(audit.GetProperty("items").GetArrayLength() >= 5);
    }

    [Fact]
    public async Task Updating_details_keeps_status_and_records_changed_fields()
    {
        var c = await SignInAsync();
        var p = Prefix();
        await MastersAsync(c, p);
        var asset = await RegisterAsync(c, p);
        var tag = asset.GetProperty("assetTag").GetString()!;

        var updated = await DataAsync(await c.PutAsJsonAsync($"/api/v1/asset/assets/{tag}", new
        {
            name = "Renamed " + p,
            categoryCode = p + "LAP",
            locationCode = p + "HQ",
            serialNumber = asset.GetProperty("serialNumber").GetString(),
            condition = "Good",
            vendorCode = p + "V",
            purchaseCost = 999m,
            rowVersion = asset.GetProperty("rowVersion").GetString(),
        }));
        Assert.Equal("Renamed " + p, updated.GetProperty("name").GetString());
        Assert.Equal("InStore", updated.GetProperty("status").GetString());

        var audit = await DataAsync(await c.GetAsync($"/api/v1/platform/audit/history?module=Asset&entityType=Asset&entityId={tag}"));
        var change = audit.GetProperty("items").EnumerateArray().First(a => a.GetProperty("action").GetString() == "Update");
        Assert.Contains("name", change.GetProperty("changedFields").GetString(), StringComparison.Ordinal);

        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/v1/asset/assets/NOPE-" + p)).StatusCode);
    }

    [Fact]
    public async Task The_asset_form_uses_status_master_rules_and_links_assets()
    {
        var c = await SignInAsync();
        var p = Prefix();
        await MastersAsync(c, p);

        // An allotted status needs a user; an unallotted one must not have one; discarded statuses are not offered.
        var form = new { name = "Dock " + p, categoryCode = p + "LAP", locationCode = p + "HQ", statusCode = "ALLOCATED", assignedTo = (string?)null };
        Assert.Equal("USER_REQUIRED", await ErrorCodeAsync(await c.PostAsJsonAsync("/api/v1/asset/assets", form), HttpStatusCode.BadRequest));
        Assert.Equal("USER_NOT_ALLOWED", await ErrorCodeAsync(await c.PostAsJsonAsync("/api/v1/asset/assets", form with { statusCode = "INSTORE", assignedTo = "admin" }), HttpStatusCode.BadRequest));
        Assert.Equal("STATUS_NOT_ALLOWED", await ErrorCodeAsync(await c.PostAsJsonAsync("/api/v1/asset/assets", form with { statusCode = "RETIRED" }), HttpStatusCode.BadRequest));
        Assert.Equal("LOCATION_REQUIRED", await ErrorCodeAsync(await c.PostAsJsonAsync("/api/v1/asset/assets", new { name = "No place", categoryCode = p + "LAP" }), HttpStatusCode.BadRequest));

        var dock = await DataAsync(await c.PostAsJsonAsync("/api/v1/asset/assets", form with { assignedTo = "admin" }));
        Assert.Equal("Allocated", dock.GetProperty("status").GetString());
        Assert.Equal("admin", dock.GetProperty("assignedUserName").GetString());
        var dockTag = dock.GetProperty("assetTag").GetString()!;

        // The laptop takes the dock as a linked (child) asset; the dock cannot then take the laptop.
        var laptop = await DataAsync(await c.PostAsJsonAsync("/api/v1/asset/assets", new
        {
            name = "Laptop " + p, categoryCode = p + "LAP", locationCode = p + "HQ", linkedAssetTags = new[] { dockTag },
            amcStart = "2026-02-01", amcEnd = "2027-01-31", scrapValue = 50m, remarks = "Spare",
        }));
        var laptopTag = laptop.GetProperty("assetTag").GetString()!;
        Assert.Contains(dockTag, laptop.GetProperty("linkedAssetsJson").GetString(), StringComparison.Ordinal);
        Assert.Equal(laptopTag, (await DataAsync(await c.GetAsync($"/api/v1/asset/assets/{dockTag}"))).GetProperty("parentAssetTag").GetString());
        var refreshedDock = await DataAsync(await c.GetAsync($"/api/v1/asset/assets/{dockTag}"));
        var loop = await c.PutAsJsonAsync($"/api/v1/asset/assets/{dockTag}", new
        {
            name = "Dock " + p, categoryCode = p + "LAP", locationCode = p + "HQ", statusCode = "ALLOCATED", assignedTo = "admin",
            linkedAssetTags = new[] { laptopTag }, rowVersion = refreshedDock.GetProperty("rowVersion").GetString(),
        });
        Assert.Equal("LINK_LOOP", await ErrorCodeAsync(loop, HttpStatusCode.BadRequest));

        // Changing the status in the form is recorded in the history as an Update movement.
        var repaired = await DataAsync(await c.PutAsJsonAsync($"/api/v1/asset/assets/{laptopTag}", new
        {
            name = "Laptop " + p, categoryCode = p + "LAP", locationCode = p + "HQ", statusCode = "INREPAIR", linkedAssetTags = Array.Empty<string>(),
            rowVersion = laptop.GetProperty("rowVersion").GetString(),
        }));
        Assert.Equal("InRepair", repaired.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, repaired.GetProperty("linkedAssetsJson").ValueKind);
        var history = await DataAsync(await c.GetAsync($"/api/v1/asset/assets/{laptopTag}/history"));
        Assert.Contains(history.EnumerateArray(), m => m.GetProperty("movementType").GetString() == "Update" && m.GetProperty("toStatus").GetString() == "InRepair");
    }

    [Fact]
    public async Task Files_are_attached_downloaded_and_deleted()
    {
        var c = await SignInAsync();
        var p = Prefix();
        await MastersAsync(c, p);
        var tag = (await RegisterAsync(c, p)).GetProperty("assetTag").GetString()!;

        var pdf = Encoding.ASCII.GetBytes("%PDF-1.4\n% test invoice\n%%EOF\n");
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(pdf);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", "invoice.pdf");
        form.Add(new StringContent("Invoice"), "category");
        var uploaded = await DataAsync(await c.PostAsync($"/api/v1/asset/assets/{tag}/documents", form));
        var id = uploaded.GetProperty("publicId").GetGuid();

        var list = await DataAsync(await c.GetAsync($"/api/v1/asset/assets/{tag}/documents"));
        Assert.Equal("invoice.pdf", Assert.Single(list.EnumerateArray()).GetProperty("fileName").GetString());

        var download = await c.GetAsync($"/api/v1/asset/assets/{tag}/documents/{id}");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal(pdf, await download.Content.ReadAsByteArrayAsync());

        // A file that claims to be a PDF but is not one is refused.
        using var fake = new MultipartFormDataContent();
        fake.Add(new ByteArrayContent(Encoding.ASCII.GetBytes("MZ not a pdf")), "file", "evil.pdf");
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync($"/api/v1/asset/assets/{tag}/documents", fake)).StatusCode);

        // Another tenant cannot see the asset or its files.
        var acme = await SignInAsync("ACME");
        Assert.Equal(HttpStatusCode.NotFound, (await acme.GetAsync($"/api/v1/asset/assets/{tag}/documents")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await acme.GetAsync($"/api/v1/asset/assets/{tag}")).StatusCode);

        Assert.True((await c.DeleteAsync($"/api/v1/asset/assets/{tag}/documents/{id}")).IsSuccessStatusCode);
        Assert.Empty((await DataAsync(await c.GetAsync($"/api/v1/asset/assets/{tag}/documents"))).EnumerateArray());
    }

    [Fact]
    public async Task A_user_without_asset_permissions_is_refused()
    {
        var client = fixture.Factory.CreateClient();
        var reader = client.WithToken((await client.SignInAsync("DEMO", "reader", AmsApiFixture.ReaderPassword)).Access);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/v1/asset/assets")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PutAsJsonAsync("/api/v1/asset/categories/X", new { name = "X", isActive = true })).StatusCode);
    }
}
