using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Ams.IntegrationTests;

/// <summary>Phase 6: asset audit campaigns, scanning, discrepancies, approval and reconciliation.</summary>
[Collection(ApiCollection.Name)]
public class AuditTests(AmsApiFixture fixture)
{
    private async Task<HttpClient> SignInAsync(string user = "admin", string? password = null)
    {
        var client = fixture.Factory.CreateClient();
        return client.WithToken((await client.SignInAsync("AUDIT", user, password ?? AmsApiFixture.AdminPassword)).Access);
    }

    private async Task<(HttpClient Client, string UserName)> UserAsync(params string[] permissions)
    {
        var name = "u" + Guid.NewGuid().ToString("N")[..8];
        await fixture.CreateUserWithPermissionsAsync(fixture.AuditTenant.TenantId, name, AmsApiFixture.ReaderPassword, permissions);
        return (await SignInAsync(name, AmsApiFixture.ReaderPassword), name);
    }

    private static async Task<JsonElement> DataAsync(HttpResponseMessage response)
    {
        var body = await response.ReadEnvelopeAsync();
        Assert.True(response.IsSuccessStatusCode, body.ToString());
        return body.GetProperty("data");
    }

    private static async Task<string> ErrorAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.ReadEnvelopeAsync();
        Assert.True(expected == response.StatusCode, $"{response.StatusCode}: {body}");
        return body.GetProperty("errors")[0].GetProperty("code").GetString()!;
    }

    private static string Prefix() => "A" + Guid.NewGuid().ToString("N")[..5].ToUpperInvariant();

    /// <summary>Two locations and three assets in the first one (one allocated to admin), all in a fresh category.</summary>
    private static async Task<(string[] Tags, string Hq, string Store)> SetupAsync(HttpClient c, string p)
    {
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/locations/{p}HQ", new { name = "HQ " + p, locationType = "Building", isActive = true }));
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/locations/{p}ST", new { name = "Store " + p, locationType = "Building", isActive = true }));
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/asset/categories/{p}C", new { name = "Audit cat " + p, isActive = true }));
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/asset/types/{p}T", new { name = "Desk " + p, categoryCode = p + "C", isActive = true }));
        var tags = new string[3];
        for (var i = 0; i < 3; i++)
        {
            var a = await DataAsync(await c.PostAsJsonAsync("/api/v1/asset/assets", new { name = $"Desk {i} {p}", typeCode = p + "T", serialNumber = $"{p}-SN{i}", locationCode = p + "HQ" }));
            tags[i] = a.GetProperty("assetTag").GetString()!;
        }

        await DataAsync(await c.PostAsJsonAsync($"/api/v1/asset/assets/{tags[0]}/allocate", new { userName = "admin", locationCode = p + "HQ" }));
        return (tags, p + "HQ", p + "ST");
    }

    private static object Campaign(string p, string scopeType, string? scopeCode, string[] auditors, string? rowVersion = null) => new
    {
        name = "Year-end count " + p,
        scopeType,
        scopeCode,
        plannedStart = DateTime.UtcNow.ToString("yyyy-MM-dd"),
        plannedEnd = DateTime.UtcNow.AddDays(7).ToString("yyyy-MM-dd"),
        checklist = new[] { "Label readable", "Asset clean" },
        auditors,
        rowVersion,
    };

    private static async Task<JsonElement> StepAsync(HttpClient c, string code, string step, string? remarks = null) =>
        await DataAsync(await c.PostAsJsonAsync($"/api/v1/audit/campaigns/{code}/{step}", new { remarks }));

    [Fact]
    public async Task A_clean_count_is_verified_approved_and_closed()
    {
        var admin = await SignInAsync();
        var p = Prefix();
        var (tags, hq, _) = await SetupAsync(admin, p);
        var (auditor, auditorName) = await UserAsync("Audit.Campaigns.Conduct");
        var code = p + "-CLEAN";

        var saved = await DataAsync(await admin.PutAsJsonAsync($"/api/v1/audit/campaigns/{code}", Campaign(p, "Category", p + "C", [auditorName])));
        Assert.Equal("Planned", saved.GetProperty("status").GetString());
        Assert.Equal(auditorName, saved.GetProperty("auditors")[0].GetProperty("userName").GetString());

        // An auditor cannot start it, and sees only campaigns they audit.
        Assert.Equal("NOT_ALLOWED", await ErrorAsync(await auditor.PostAsJsonAsync($"/api/v1/audit/campaigns/{code}/start", new { }), HttpStatusCode.Forbidden));
        var started = await StepAsync(admin, code, "start");
        Assert.Equal("InProgress", started.GetProperty("status").GetString());
        Assert.Equal(3, started.GetProperty("totalItems").GetInt32());
        var mine = await DataAsync(await auditor.GetAsync("/api/v1/audit/campaigns"));
        Assert.Equal(code, Assert.Single(mine.GetProperty("items").EnumerateArray()).GetProperty("code").GetString());

        // Scan by tag, by serial and by the label's QR address.
        var s1 = await DataAsync(await auditor.PostAsJsonAsync($"/api/v1/audit/campaigns/{code}/scan", new { code = tags[0], condition = "Good", locationCode = hq, foundUserName = "admin", checklist = new[] { new { item = "Label readable", done = true } } }));
        Assert.Equal("Verified", s1.GetProperty("outcome").GetString());
        Assert.Equal("Found", s1.GetProperty("item").GetProperty("result").GetString());
        var s2 = await DataAsync(await auditor.PostAsJsonAsync($"/api/v1/audit/campaigns/{code}/scan", new { code = p + "-SN1", condition = "Good", locationCode = hq }));
        Assert.Equal(tags[1], s2.GetProperty("item").GetProperty("assetTag").GetString());
        var s3 = await DataAsync(await auditor.PostAsJsonAsync($"/api/v1/audit/campaigns/{code}/scan", new { code = $"https://ams.example.com/assets/{tags[2]}", condition = "Fair", locationCode = hq }));
        Assert.Equal("Verified", s3.GetProperty("outcome").GetString());

        // Scanning again does not count twice unless confirmed.
        var again = await DataAsync(await auditor.PostAsJsonAsync($"/api/v1/audit/campaigns/{code}/scan", new { code = tags[0] }));
        Assert.Equal("AlreadyScanned", again.GetProperty("outcome").GetString());
        Assert.Equal(1, again.GetProperty("item").GetProperty("scanCount").GetInt32());

        var submitted = await StepAsync(auditor, code, "submit");
        Assert.Equal("Verified", submitted.GetProperty("status").GetString());
        Assert.Equal(0, submitted.GetProperty("discrepancies").GetInt32());
        Assert.Equal("NOT_ALLOWED", await ErrorAsync(await auditor.PostAsJsonAsync($"/api/v1/audit/campaigns/{code}/approve", new { }), HttpStatusCode.Forbidden));
        Assert.Equal("Approved", (await StepAsync(admin, code, "approve")).GetProperty("status").GetString());
        Assert.Equal("Closed", (await StepAsync(admin, code, "close")).GetProperty("status").GetString());

        var history = await DataAsync(await admin.GetAsync($"/api/v1/audit/assets/{tags[0]}/history"));
        Assert.Equal("Found", history[0].GetProperty("result").GetString());
    }

    [Fact]
    public async Task Discrepancies_are_found_reviewed_reconciled_into_the_asset_register_and_approved()
    {
        var admin = await SignInAsync();
        var p = Prefix();
        var (tags, hq, store) = await SetupAsync(admin, p);
        var code = p + "-DISC";
        await DataAsync(await admin.PutAsJsonAsync($"/api/v1/audit/campaigns/{code}", Campaign(p, "Location", hq, ["admin"])));
        await StepAsync(admin, code, "start");

        // tags[0] found in the store (wrong location), tags[1] damaged, tags[2] never scanned (missing), plus an unknown label twice.
        await DataAsync(await admin.PostAsJsonAsync($"/api/v1/audit/campaigns/{code}/scan", new { code = tags[0], condition = "Good", locationCode = store }));
        await DataAsync(await admin.PostAsJsonAsync($"/api/v1/audit/campaigns/{code}/scan", new { code = tags[1], condition = "Damaged", locationCode = hq, notes = "Cracked top" }));
        var unknown = await DataAsync(await admin.PostAsJsonAsync($"/api/v1/audit/campaigns/{code}/scan", new { code = p + "-NOLABEL", description = "Grey filing cabinet", locationCode = hq }));
        Assert.Equal("Unregistered", unknown.GetProperty("outcome").GetString());
        var dup = await DataAsync(await admin.PostAsJsonAsync($"/api/v1/audit/campaigns/{code}/scan", new { code = p + "-NOLABEL", confirmDuplicate = true }));
        Assert.Equal("Duplicate", dup.GetProperty("outcome").GetString());

        var submitted = await StepAsync(admin, code, "submit");
        Assert.Equal("DiscrepancyFound", submitted.GetProperty("status").GetString());
        Assert.Equal(1, submitted.GetProperty("missingItems").GetInt32());
        Assert.Equal(1, submitted.GetProperty("unregisteredItems").GetInt32());
        Assert.Equal(1, submitted.GetProperty("locationMismatches").GetInt32());
        Assert.Equal(1, submitted.GetProperty("damagedItems").GetInt32());
        Assert.Equal(4, submitted.GetProperty("unresolvedDiscrepancies").GetInt32());

        // Reconciling needs the review step; approving needs every discrepancy reconciled.
        var items = (await DataAsync(await admin.GetAsync($"/api/v1/audit/campaigns/{code}/items?filter=Unresolved"))).GetProperty("items").EnumerateArray().ToList();
        long Id(Func<JsonElement, bool> pick) => items.First(pick).GetProperty("itemId").GetInt64();
        var moved = Id(i => i.GetProperty("assetTag").GetString() == tags[0]);
        Assert.Equal("NOT_UNDER_REVIEW", await ErrorAsync(await admin.PostAsJsonAsync($"/api/v1/audit/campaigns/{code}/items/{moved}/resolve", new { resolution = "Accepted" }), HttpStatusCode.Conflict));
        await StepAsync(admin, code, "review");
        Assert.Equal("UNRESOLVED_DISCREPANCIES", await ErrorAsync(await admin.PostAsJsonAsync($"/api/v1/audit/campaigns/{code}/approve", new { }), HttpStatusCode.Conflict));

        var r1 = await DataAsync(await admin.PostAsJsonAsync($"/api/v1/audit/campaigns/{code}/items/{moved}/resolve", new { resolution = "AssetUpdated", notes = "Moved to store" }));
        Assert.Equal("AssetUpdated", r1.GetProperty("resolution").GetString());
        var asset0 = await DataAsync(await admin.GetAsync($"/api/v1/asset/assets/{tags[0]}"));
        Assert.Equal(store, asset0.GetProperty("locationCode").GetString());

        await DataAsync(await admin.PostAsJsonAsync($"/api/v1/audit/campaigns/{code}/items/{Id(i => i.GetProperty("assetTag").GetString() == tags[1])}/resolve", new { resolution = "SentToRepair" }));
        Assert.Equal("InRepair", (await DataAsync(await admin.GetAsync($"/api/v1/asset/assets/{tags[1]}"))).GetProperty("status").GetString());

        var missing = Id(i => i.GetProperty("assetTag").GetString() == tags[2]);
        Assert.Equal("NOTHING_TO_UPDATE", await ErrorAsync(await admin.PostAsJsonAsync($"/api/v1/audit/campaigns/{code}/items/{missing}/resolve", new { resolution = "AssetUpdated" }), HttpStatusCode.Conflict));
        await DataAsync(await admin.PostAsJsonAsync($"/api/v1/audit/campaigns/{code}/items/{missing}/resolve", new { resolution = "MarkedLost" }));
        Assert.Equal("Lost", (await DataAsync(await admin.GetAsync($"/api/v1/asset/assets/{tags[2]}"))).GetProperty("status").GetString());

        var cabinet = await DataAsync(await admin.PostAsJsonAsync("/api/v1/asset/assets", new { name = "Filing cabinet " + p, typeCode = p + "T", locationCode = hq }));
        var cabinetTag = cabinet.GetProperty("assetTag").GetString();
        await DataAsync(await admin.PostAsJsonAsync($"/api/v1/audit/campaigns/{code}/items/{Id(i => i.GetProperty("result").GetString() == "Unregistered")}/resolve", new { resolution = "Registered", assetTag = cabinetTag }));

        var approved = await StepAsync(admin, code, "approve");
        Assert.Equal("Approved", approved.GetProperty("status").GetString());
        Assert.Equal(0, approved.GetProperty("unresolvedDiscrepancies").GetInt32());

        var dash = await DataAsync(await admin.GetAsync("/api/v1/audit/dashboard"));
        Assert.True(dash.GetProperty("discrepancies").EnumerateArray().First(k => k.GetProperty("kind").GetString() == "Missing").GetProperty("items").GetInt32() >= 1);
    }

    [Fact]
    public async Task Recount_returns_missing_assets_to_pending_and_out_of_scope_finds_are_flagged()
    {
        var admin = await SignInAsync();
        var p = Prefix();
        var (tags, hq, _) = await SetupAsync(admin, p);
        var code = p + "-RECOUNT";
        await DataAsync(await admin.PutAsJsonAsync($"/api/v1/audit/campaigns/{code}", new
        {
            name = "Spot check " + p,
            scopeType = "Assets",
            scopeTags = new[] { tags[0], tags[1] },
            plannedStart = DateTime.UtcNow.ToString("yyyy-MM-dd"),
            plannedEnd = DateTime.UtcNow.ToString("yyyy-MM-dd"),
            auditors = new[] { "admin" },
        }));
        await DataAsync(await admin.PutAsJsonAsync($"/api/v1/audit/campaigns/{p}-EMPTY", new
        {
            name = "No auditors",
            scopeType = "All",
            plannedStart = DateTime.UtcNow.ToString("yyyy-MM-dd"),
            plannedEnd = DateTime.UtcNow.ToString("yyyy-MM-dd"),
        }));
        Assert.Equal("AUDITORS_REQUIRED", await ErrorAsync(await admin.PostAsJsonAsync($"/api/v1/audit/campaigns/{p}-EMPTY/start", new { }), HttpStatusCode.BadRequest));

        await StepAsync(admin, code, "start");
        var outside = await DataAsync(await admin.PostAsJsonAsync($"/api/v1/audit/campaigns/{code}/scan", new { code = tags[2], locationCode = hq }));
        Assert.Equal("OutOfScope", outside.GetProperty("outcome").GetString());
        await DataAsync(await admin.PostAsJsonAsync($"/api/v1/audit/campaigns/{code}/scan", new { code = tags[0], locationCode = hq }));

        var first = await StepAsync(admin, code, "submit");
        Assert.Equal("DiscrepancyFound", first.GetProperty("status").GetString());
        Assert.Equal(1, first.GetProperty("outOfScopeItems").GetInt32());
        Assert.Equal(1, first.GetProperty("missingItems").GetInt32());

        Assert.Equal("REMARKS_REQUIRED", await ErrorAsync(await admin.PostAsJsonAsync($"/api/v1/audit/campaigns/{code}/recount", new { }), HttpStatusCode.BadRequest));
        var recount = await StepAsync(admin, code, "recount", "Second floor was locked");
        Assert.Equal("InProgress", recount.GetProperty("status").GetString());
        Assert.Equal(1, recount.GetProperty("pendingItems").GetInt32());

        // Set by hand: found without a readable label.
        var pending = (await DataAsync(await admin.GetAsync($"/api/v1/audit/campaigns/{code}/items?filter=Pending"))).GetProperty("items")[0];
        var set = await DataAsync(await admin.PutAsJsonAsync($"/api/v1/audit/campaigns/{code}/items/{pending.GetProperty("itemId").GetInt64()}", new { result = "Found", condition = "Good", locationCode = hq, notes = "Label worn" }));
        Assert.Equal("Found", set.GetProperty("result").GetString());
        Assert.Equal(1, (await StepAsync(admin, code, "submit")).GetProperty("unresolvedDiscrepancies").GetInt32());
    }

    [Fact]
    public async Task Scanning_is_limited_to_the_campaigns_auditors_while_in_progress()
    {
        var admin = await SignInAsync();
        var p = Prefix();
        var (tags, _, _) = await SetupAsync(admin, p);
        var (outsider, _) = await UserAsync("Audit.Campaigns.Conduct", "Audit.Campaigns.Read");
        var (_, employee) = await UserAsync("Asset.Assets.Read");
        await DataAsync(await admin.PostAsJsonAsync($"/api/v1/asset/assets/{tags[0]}/transfer", new { userName = employee }));
        var code = p + "-LOCK";
        await DataAsync(await admin.PutAsJsonAsync($"/api/v1/audit/campaigns/{code}", Campaign(p, "Employee", employee, ["admin"])));

        Assert.Equal("NOT_IN_PROGRESS", await ErrorAsync(await admin.PostAsJsonAsync($"/api/v1/audit/campaigns/{code}/scan", new { code = tags[0] }), HttpStatusCode.Conflict));
        var started = await StepAsync(admin, code, "start");
        Assert.Equal(1, started.GetProperty("totalItems").GetInt32());
        Assert.Equal("NOT_AUDITOR", await ErrorAsync(await outsider.PostAsJsonAsync($"/api/v1/audit/campaigns/{code}/scan", new { code = tags[0] }), HttpStatusCode.Forbidden));

        // The scope is fixed once started.
        var current = await DataAsync(await admin.GetAsync($"/api/v1/audit/campaigns/{code}"));
        var changed = await DataAsync(await admin.PutAsJsonAsync($"/api/v1/audit/campaigns/{code}", Campaign(p, "All", null, ["admin"], current.GetProperty("rowVersion").GetString())));
        Assert.Equal("Employee", changed.GetProperty("scopeType").GetString());

        Assert.Equal("Cancelled", (await StepAsync(admin, code, "cancel", "Planned again for next quarter")).GetProperty("status").GetString());
        Assert.Equal("CAMPAIGN_NOT_FOUND", await ErrorAsync(await admin.GetAsync("/api/v1/audit/campaigns/NOPE-" + p), HttpStatusCode.NotFound));
    }
}
