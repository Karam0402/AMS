using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Ams.IntegrationTests;

/// <summary>Phase 3 step 2: organisations, department and location trees, import, and the platform operator.</summary>
[Collection(ApiCollection.Name)]
public class OrganizationTests(AmsApiFixture fixture)
{
    private async Task<HttpClient> SignInAsync(string tenant, string user = "admin")
    {
        var client = fixture.Factory.CreateClient();
        return client.WithToken((await client.SignInAsync(tenant, user, AmsApiFixture.AdminPassword)).Access);
    }

    private static string Unique(string prefix) => prefix + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    private static async Task<JsonElement> DataAsync(HttpResponseMessage response)
    {
        var body = await response.ReadEnvelopeAsync();
        Assert.True(response.IsSuccessStatusCode, body.ToString());
        return body.GetProperty("data");
    }

    private static Task<HttpResponseMessage> PutLocation(HttpClient c, string code, string name, string? parent, bool active = true, string? rowVersion = null, string type = "Site") =>
        c.PutAsJsonAsync($"/api/v1/platform/locations/{code}", new { name, parentCode = parent, locationType = type, isActive = active, rowVersion });

    [Fact]
    public async Task Location_tree_loads_one_level_at_a_time_and_search_returns_the_path()
    {
        var c = await SignInAsync("ORGS");
        var p = Unique("T");
        await DataAsync(await PutLocation(c, p + "IN", "India " + p, null, type: "Country"));
        await DataAsync(await PutLocation(c, p + "MH", "Maharashtra " + p, p + "IN", type: "State"));
        var city = await DataAsync(await PutLocation(c, p + "PUN", "Pune " + p, p + "MH", type: "City"));
        Assert.Equal(3, city.GetProperty("depth").GetInt32());
        Assert.Equal(p + "MH", city.GetProperty("parentCode").GetString());

        var top = await DataAsync(await c.GetAsync("/api/v1/platform/locations?pageSize=500"));
        var india = top.GetProperty("items").EnumerateArray().Single(n => n.GetProperty("code").GetString() == p + "IN");
        Assert.True(india.GetProperty("hasChildren").GetBoolean());

        var states = await DataAsync(await c.GetAsync($"/api/v1/platform/locations?parent={p}IN"));
        Assert.Equal(p + "MH", states.GetProperty("items")[0].GetProperty("code").GetString());

        var found = await DataAsync(await c.GetAsync($"/api/v1/platform/locations/search?q=Pune {p}"));
        Assert.Equal($"{p}IN/{p}MH", found[0].GetProperty("parentPath").GetString());

        var byCode = await DataAsync(await c.GetAsync($"/api/v1/platform/locations/search?q={p}PUN"));
        Assert.Equal(p + "PUN", byCode[0].GetProperty("code").GetString());
    }

    [Fact]
    public async Task Tree_rules_cycles_depth_and_active_children_are_enforced()
    {
        var c = await SignInAsync("ORGS");
        var p = Unique("R");
        await DataAsync(await PutLocation(c, p + "A", "A", null));
        await DataAsync(await PutLocation(c, p + "B", "B", p + "A"));

        var cycle = await PutLocation(c, p + "A", "A", p + "B");
        Assert.Equal("TREE_CYCLE", (await cycle.ReadEnvelopeAsync()).ErrorCode());

        var off = await PutLocation(c, p + "A", "A", null, active: false);
        Assert.Equal("HAS_ACTIVE_CHILDREN", (await off.ReadEnvelopeAsync()).ErrorCode());

        var parent = p + "B";
        for (var i = 3; i <= 10; i++)
        {
            await DataAsync(await PutLocation(c, $"{p}L{i}", $"Level {i}", parent));
            parent = $"{p}L{i}";
        }

        var tooDeep = await PutLocation(c, p + "L11", "Level 11", parent);
        Assert.Equal("TREE_TOO_DEEP", (await tooDeep.ReadEnvelopeAsync()).ErrorCode());

        // Moving B (with 8 levels below it) under another level-2 node would go past level 10.
        await DataAsync(await PutLocation(c, p + "X", "X", null));
        await DataAsync(await PutLocation(c, p + "Y", "Y", p + "X"));
        var move = await PutLocation(c, p + "B", "B", p + "Y");
        Assert.Equal("TREE_TOO_DEEP", (await move.ReadEnvelopeAsync()).ErrorCode());

        // Moving the last level up keeps depth correct.
        var moved = await DataAsync(await PutLocation(c, $"{p}L10", "Level 10", p + "A"));
        Assert.Equal(2, moved.GetProperty("depth").GetInt32());

        var details = await DataAsync(await c.GetAsync($"/api/v1/platform/locations/{p}X"));
        var stale = details.GetProperty("rowVersion").GetString();
        await DataAsync(await PutLocation(c, p + "X", "X renamed", null, rowVersion: stale));
        var conflict = await PutLocation(c, p + "X", "X again", null, rowVersion: stale);
        Assert.Equal("LOCATION_CHANGED", (await conflict.ReadEnvelopeAsync()).ErrorCode());

        var badType = await PutLocation(c, p + "Z", "Z", null, type: "Planet");
        Assert.Equal("INVALID_LOCATION_TYPE", (await badType.ReadEnvelopeAsync()).ErrorCode());
    }

    [Fact]
    public async Task Import_previews_problems_and_saves_all_or_nothing()
    {
        var c = await SignInAsync("ORGS");
        var p = Unique("I");
        var bad = new
        {
            rows = new object[]
            {
                new { code = p + "1", name = "Root" },
                new { code = p + "2", name = "Child", parentCode = p + "1" },
                new { code = p + "2", name = "Duplicate" },
                new { code = p + "3", name = "Orphan", parentCode = "NOPE-" + p },
            },
        };
        var preview = await DataAsync(await c.PostAsJsonAsync("/api/v1/platform/locations/import?validateOnly=false", bad));
        Assert.False(preview.GetProperty("saved").GetBoolean());
        Assert.Equal(3, preview.GetProperty("problems").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/v1/platform/locations/{p}1")).StatusCode);

        var good = new
        {
            rows = new object[]
            {
                new { code = p + "C", name = "Grandchild", parentCode = p + "B", locationType = "Room" },
                new { code = p + "B", name = "Child", parentCode = p + "A", locationType = "Building" },
                new { code = p + "A", name = "Root", locationType = "Site" },
            },
        };
        var check = await DataAsync(await c.PostAsJsonAsync("/api/v1/platform/locations/import", good));
        Assert.Equal(0, check.GetProperty("problems").GetArrayLength());
        Assert.False(check.GetProperty("saved").GetBoolean());

        var saved = await DataAsync(await c.PostAsJsonAsync("/api/v1/platform/locations/import?validateOnly=false", good));
        Assert.True(saved.GetProperty("saved").GetBoolean());
        Assert.Equal(3, saved.GetProperty("inserted").GetInt32());
        var grandchild = await DataAsync(await c.GetAsync($"/api/v1/platform/locations/{p}C"));
        Assert.Equal(3, grandchild.GetProperty("depth").GetInt32());
        Assert.Equal(p + "B", grandchild.GetProperty("parentCode").GetString());

        var rename = await DataAsync(await c.PostAsJsonAsync("/api/v1/platform/locations/import?validateOnly=false",
            new { rows = new object[] { new { code = p + "A", name = "Root renamed" } } }));
        Assert.Equal(1, rename.GetProperty("updated").GetInt32());
    }

    [Fact]
    public async Task Organisations_and_departments_link_to_users()
    {
        var c = await SignInAsync("ORGS");
        var org = Unique("O");
        var dep = Unique("D");
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/organizations/{org}", new { name = "Head office", isActive = true, extraFields = new { gst = "27ABCDE1234F1Z5" } }));
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/departments/{dep}", new { name = "Finance", organizationCode = org, isActive = true }));
        var sub = await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/departments/{dep}-AP", new { name = "Payables", parentCode = dep, isActive = true }));
        Assert.Equal(2, sub.GetProperty("depth").GetInt32());

        var orgs = await DataAsync(await c.GetAsync("/api/v1/platform/organizations"));
        var item = orgs.EnumerateArray().Single(o => o.GetProperty("code").GetString() == org);
        Assert.Equal(1, item.GetProperty("departmentCount").GetInt32());
        Assert.Contains("27ABCDE", item.GetProperty("extraJson").GetString(), StringComparison.Ordinal);

        var inUse = await c.PutAsJsonAsync($"/api/v1/platform/organizations/{org}", new { name = "Head office", isActive = false });
        Assert.Equal("ORGANIZATION_IN_USE", (await inUse.ReadEnvelopeAsync()).ErrorCode());

        var notObject = await c.PutAsJsonAsync($"/api/v1/platform/organizations/{org}", new { name = "Head office", isActive = true, extraFields = new[] { 1, 2 } });
        Assert.Equal(HttpStatusCode.BadRequest, notObject.StatusCode);

        var user = await c.PostAsJsonAsync("/api/v1/platform/users", new { userName = Unique("u"), displayName = "Payables clerk", departmentCode = dep + "-AP", temporaryPassword = "Temp-Pass-2026x", roles = Array.Empty<string>() });
        Assert.Equal(HttpStatusCode.OK, user.StatusCode);
    }

    [Fact]
    public async Task Customers_cannot_see_tenants_or_hold_system_permissions()
    {
        var demo = await SignInAsync("DEMO");
        Assert.Equal(HttpStatusCode.Forbidden, (await demo.GetAsync("/api/v1/system/tenants")).StatusCode);
        var me = await DataAsync(await demo.GetAsync("/api/v1/me"));
        Assert.DoesNotContain(me.GetProperty("permissions").EnumerateArray(), p => p.GetString()!.StartsWith("System.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Operator_creates_suspends_and_reactivates_a_tenant_and_sees_counts_only()
    {
        var op = await SignInAsync("SYSTEM", "operator");
        var list = await DataAsync(await op.GetAsync("/api/v1/system/tenants"));
        var demo = list.EnumerateArray().Single(t => t.GetProperty("code").GetString() == "DEMO");
        Assert.True(demo.GetProperty("usage").GetProperty("activeUsers").GetInt64() >= 1);

        var code = Unique("NEW");
        var created = await DataAsync(await op.PostAsJsonAsync("/api/v1/system/tenants", new
        {
            code, name = "New customer", adminUserName = "admin", adminDisplayName = "First admin", temporaryPassword = "Temp-Pass-2026x",
        }));
        Assert.Equal(code, created.GetProperty("code").GetString());

        var again = await op.PostAsJsonAsync("/api/v1/system/tenants", new { code, name = "Dup", adminUserName = "admin", adminDisplayName = "A", temporaryPassword = "Temp-Pass-2026x" });
        Assert.Equal("TENANT_CODE_TAKEN", (await again.ReadEnvelopeAsync()).ErrorCode());

        var customer = fixture.Factory.CreateClient();
        var login = await DataAsync(await customer.LoginAsync(code, "admin", "Temp-Pass-2026x"));
        Assert.True(login.GetProperty("user").GetProperty("mustChangePassword").GetBoolean());
        var refreshToken = login.GetProperty("refreshToken").GetString();

        await DataAsync(await op.PostAsync($"/api/v1/system/tenants/{code}/suspend", null));
        Assert.Equal(HttpStatusCode.Unauthorized, (await customer.LoginAsync(code, "admin", "Temp-Pass-2026x")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await customer.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken })).StatusCode);

        await DataAsync(await op.PostAsync($"/api/v1/system/tenants/{code}/reactivate", null));
        Assert.Equal(HttpStatusCode.OK, (await customer.LoginAsync(code, "admin", "Temp-Pass-2026x")).StatusCode);

        var self = await op.PostAsync("/api/v1/system/tenants/SYSTEM/suspend", null);
        Assert.Equal("SYSTEM_TENANT", (await self.ReadEnvelopeAsync()).ErrorCode());
    }
}
