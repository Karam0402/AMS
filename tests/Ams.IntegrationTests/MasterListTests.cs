using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using static Ams.IntegrationTests.FormBuilderTests;

namespace Ams.IntegrationTests;

/// <summary>
/// Locations, departments and asset categories are single masters that every module and every Form Builder
/// dropdown reads through the SYS_ lists.
/// </summary>
[Collection(ApiCollection.Name)]
public class MasterListTests(AmsApiFixture fixture)
{
    private async Task<HttpClient> AdminAsync(string tenant = "DEMO")
    {
        var client = fixture.Factory.CreateClient();
        return client.WithToken((await client.SignInAsync(tenant, "admin", AmsApiFixture.AdminPassword)).Access);
    }

    private static string Prefix() => "M" + Guid.NewGuid().ToString("N")[..5].ToUpperInvariant();

    private static JsonElement Item(JsonElement list, string code) =>
        list.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("code").GetString() == code);

    [Fact]
    public async Task Master_lists_serve_live_locations_and_categories_with_parent_paths()
    {
        var c = await AdminAsync();
        var p = Prefix();
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/locations/{p}IN", new { name = "India " + p, locationType = "Country", isActive = true }));
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/locations/{p}DEL", new { name = "New Delhi " + p, parentCode = p + "IN", locationType = "City", isActive = true }));
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/asset/categories/{p}IT", new { name = "IT " + p, isActive = true }));
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/asset/categories/{p}LAP", new { name = "Laptops " + p, parentCode = p + "IT", isActive = true }));

        var lists = (await DataAsync(await c.GetAsync("/api/v1/configuration/lookups"))).GetProperty("data").EnumerateArray().ToList();
        foreach (var code in new[] { "SYS_LOCATIONS", "SYS_DEPARTMENTS", "SYS_ASSET_CATEGORIES" })
        {
            Assert.True(lists.Single(l => l.GetProperty("code").GetString() == code).GetProperty("isSystem").GetBoolean());
        }

        var locations = (await DataAsync(await c.GetAsync($"/api/v1/configuration/lookups/SYS_LOCATIONS?codes={p}DEL,{p}IN"))).GetProperty("data");
        Assert.True(locations.GetProperty("isSystem").GetBoolean());
        Assert.True(locations.GetProperty("serverSearch").GetBoolean());
        Assert.Equal(2, locations.GetProperty("items").GetArrayLength());
        var delhi = Item(locations, p + "DEL");
        Assert.Equal("New Delhi " + p, delhi.GetProperty("label").GetString());
        Assert.Equal("India " + p, delhi.GetProperty("hint").GetString());

        var categories = (await DataAsync(await c.GetAsync("/api/v1/configuration/lookups/SYS_ASSET_CATEGORIES"))).GetProperty("data");
        Assert.Equal("IT " + p, Item(categories, p + "LAP").GetProperty("hint").GetString());
        Assert.True(Item(categories, p + "IT").GetProperty("sortOrder").GetInt32() < Item(categories, p + "LAP").GetProperty("sortOrder").GetInt32());
    }

    [Fact]
    public async Task Large_master_lists_are_searched_on_the_server_and_never_sent_whole()
    {
        var c = await AdminAsync();
        var p = Prefix();
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/locations/{p}IN", new { name = "India " + p, locationType = "Country", isActive = true }));
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/locations/{p}DEL", new { name = "New Delhi " + p, parentCode = p + "IN", locationType = "City", isActive = true }));

        // No term: only the top level, so a tree of any size answers at once.
        var top = (await DataAsync(await c.GetAsync("/api/v1/configuration/lookups/SYS_LOCATIONS?top=200"))).GetProperty("data").GetProperty("items").EnumerateArray().ToList();
        Assert.Contains(top, i => i.GetProperty("code").GetString() == p + "IN");
        Assert.DoesNotContain(top, i => i.GetProperty("code").GetString() == p + "DEL");

        // A word inside the name finds it, with its parent path; an exact code ranks first.
        var byWord = (await DataAsync(await c.GetAsync($"/api/v1/configuration/lookups/SYS_LOCATIONS?q=delhi {p}"))).GetProperty("data");
        Assert.Equal("India " + p, Item(byWord, p + "DEL").GetProperty("hint").GetString());
        var byCode = (await DataAsync(await c.GetAsync($"/api/v1/configuration/lookups/SYS_LOCATIONS?q={p}IN"))).GetProperty("data").GetProperty("items");
        Assert.Equal(p + "IN", byCode[0].GetProperty("code").GetString());

        var limited = (await DataAsync(await c.GetAsync($"/api/v1/configuration/lookups/SYS_LOCATIONS?q={p}&top=1"))).GetProperty("data").GetProperty("items");
        Assert.Equal(1, limited.GetArrayLength());
    }

    [Fact]
    public async Task Master_lists_cannot_be_overwritten_as_dropdown_lists()
    {
        var c = await AdminAsync();
        var response = await c.PutAsJsonAsync("/api/v1/configuration/lookups/SYS_LOCATIONS", new { name = "Mine", items = new[] { new { code = "X", label = "X" } } });
        Assert.Equal("RESERVED_LIST_CODE", (await DataAsync(response, HttpStatusCode.BadRequest)).ErrorCode());
    }

    [Fact]
    public async Task Form_fields_can_pick_from_the_location_master_and_records_are_checked_against_it()
    {
        var c = await AdminAsync();
        var p = Prefix();
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/locations/{p}HQ", new { name = "HQ " + p, locationType = "Building", isActive = true }));
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/locations/{p}OLD", new { name = "Old " + p, locationType = "Building", isActive = false }));

        var code = "SITE_" + p;
        var definition = new
        {
            fields = new object[]
            {
                new { code = "Name", label = "Name", type = "text", sortOrder = 1, required = true },
                new { code = "Location", label = "Location", type = "dropdown", sortOrder = 2, required = true, lookupList = "SYS_LOCATIONS" },
                new { code = "Category", label = "Category", type = "multiselect", sortOrder = 3, lookupList = "SYS_ASSET_CATEGORIES" },
            },
        };
        await DataAsync(await c.PostAsJsonAsync("/api/v1/configuration/forms", new { code, name = "Site visit", module = "Asset", definition }));
        await DataAsync(await c.PostAsJsonAsync($"/api/v1/configuration/forms/{code}/publish", new { }));

        await DataAsync(await c.PostAsJsonAsync($"/api/v1/forms/{code}/records", new { data = Fields(("Name", "Visit"), ("Location", p + "HQ")) }));

        foreach (var bad in new[] { p + "OLD", p + "NOPE" })
        {
            var refused = await c.PostAsJsonAsync($"/api/v1/forms/{code}/records", new { data = Fields(("Name", "Visit"), ("Location", bad)) });
            var body = await DataAsync(refused, HttpStatusCode.BadRequest);
            Assert.Contains(body.GetProperty("errors").EnumerateArray(), e => e.GetProperty("field").GetString() == "data.Location");
        }
    }

    [Fact]
    public async Task Master_lists_only_show_the_callers_own_organisation()
    {
        var demo = await AdminAsync();
        var p = Prefix();
        await DataAsync(await demo.PutAsJsonAsync($"/api/v1/platform/locations/{p}X", new { name = "Secret " + p, locationType = "Site", isActive = true }));

        var acme = await AdminAsync("ACME");
        var list = (await DataAsync(await acme.GetAsync($"/api/v1/configuration/lookups/SYS_LOCATIONS?codes={p}X"))).GetProperty("data");
        Assert.DoesNotContain(list.GetProperty("items").EnumerateArray(), i => i.GetProperty("code").GetString() == p + "X");
    }

    [Fact]
    public async Task Status_types_are_fixed_and_statuses_belong_to_one_type_and_optional_categories()
    {
        var c = await AdminAsync();
        var p = Prefix();
        var types = (await DataAsync(await c.GetAsync("/api/v1/platform/status-types"))).GetProperty("data").EnumerateArray().Select(t => t.GetProperty("code").GetString()).ToList();
        Assert.Equal(["Allotted", "Unallotted", "Discarded"], types);

        // A new organisation starts with the standard statuses.
        var standard = (await DataAsync(await c.GetAsync("/api/v1/platform/statuses"))).GetProperty("data").EnumerateArray().ToList();
        Assert.Contains(standard, s => s.GetProperty("code").GetString() == "ALLOCATED" && s.GetProperty("statusTypeCode").GetString() == "Allotted");

        await DataAsync(await c.PutAsJsonAsync($"/api/v1/asset/categories/{p}VEH", new { name = "Vehicles " + p, isActive = true }));
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/statuses/{p}SCRAP", new { name = "Scrapped " + p, statusTypeCode = "Discarded", isActive = true, categoryCodes = new[] { p + "VEH" } }));
        var saved = (await DataAsync(await c.GetAsync("/api/v1/platform/statuses"))).GetProperty("data").EnumerateArray().Single(s => s.GetProperty("code").GetString() == p + "SCRAP");
        Assert.Equal("Discarded", saved.GetProperty("statusTypeCode").GetString());
        Assert.Equal([p + "VEH"], saved.GetProperty("categoryCodes").EnumerateArray().Select(x => x.GetString()).ToList());

        var badType = await c.PutAsJsonAsync($"/api/v1/platform/statuses/{p}X", new { name = "X", statusTypeCode = "Broken", isActive = true });
        Assert.Equal("UNKNOWN_STATUS_TYPE", (await DataAsync(badType, HttpStatusCode.BadRequest)).ErrorCode());
        var badCategory = await c.PutAsJsonAsync($"/api/v1/platform/statuses/{p}Y", new { name = "Y", statusTypeCode = "Allotted", isActive = true, categoryCodes = new[] { "NOPE" + p } });
        Assert.Equal("UNKNOWN_CATEGORY", (await DataAsync(badCategory, HttpStatusCode.BadRequest)).ErrorCode());

        // Statuses are a shared master list too, and stay inside the organisation.
        var list = (await DataAsync(await c.GetAsync($"/api/v1/configuration/lookups/SYS_STATUSES"))).GetProperty("data");
        Assert.Equal("Discarded assets", Item(list, p + "SCRAP").GetProperty("hint").GetString());
        var acme = await AdminAsync("ACME");
        var other = (await DataAsync(await acme.GetAsync("/api/v1/platform/statuses"))).GetProperty("data").EnumerateArray();
        Assert.DoesNotContain(other, s => s.GetProperty("code").GetString() == p + "SCRAP");
    }

    [Fact]
    public async Task Statuses_can_sit_under_a_parent_of_the_same_type_up_to_three_levels()
    {
        var c = await AdminAsync();
        var p = Prefix();
        Task<HttpResponseMessage> Save(string code, string type, string? parent) =>
            c.PutAsJsonAsync($"/api/v1/platform/statuses/{p}{code}", new { name = code + " " + p, statusTypeCode = type, parentCode = parent is null ? null : p + parent, isActive = true });

        await DataAsync(await Save("GONE", "Discarded", null));
        await DataAsync(await Save("SOLD", "Discarded", "GONE"));
        await DataAsync(await Save("AUCT", "Discarded", "SOLD"));
        var row = (await DataAsync(await c.GetAsync("/api/v1/platform/statuses"))).GetProperty("data").EnumerateArray().Single(s => s.GetProperty("code").GetString() == p + "SOLD");
        Assert.Equal(p + "GONE", row.GetProperty("parentCode").GetString());
        Assert.False(string.IsNullOrEmpty(row.GetProperty("changedBy").GetString()));

        Assert.Equal("PARENT_TYPE_MISMATCH", (await DataAsync(await Save("USE", "Allotted", "GONE"), HttpStatusCode.BadRequest)).ErrorCode());
        Assert.Equal("STATUS_TOO_DEEP", (await DataAsync(await Save("DEEP", "Discarded", "AUCT"), HttpStatusCode.BadRequest)).ErrorCode());
        Assert.Equal("STATUS_CYCLE", (await DataAsync(await Save("GONE", "Discarded", "SOLD"), HttpStatusCode.BadRequest)).ErrorCode());
    }

    [Fact]
    public async Task Locations_list_as_a_paged_table_with_parent_and_last_change()
    {
        var c = await AdminAsync();
        var p = Prefix();
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/locations/{p}A", new { name = "Alpha " + p, locationType = "Site", isActive = true }));
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/locations/{p}AB", new { name = "Beta " + p, parentCode = p + "A", locationType = "Building", isActive = true }));

        var body = await DataAsync(await c.GetAsync($"/api/v1/platform/locations/table?q={p}&pageSize=1"));
        var data = body.GetProperty("data");
        Assert.Equal(2, data.GetProperty("total").GetInt64());
        Assert.Equal(p + "A", data.GetProperty("items")[0].GetProperty("code").GetString());
        Assert.True(data.GetProperty("items")[0].GetProperty("hasChildren").GetBoolean());

        var second = (await DataAsync(await c.GetAsync($"/api/v1/platform/locations/table?q={p}&pageSize=1&page=2"))).GetProperty("data").GetProperty("items")[0];
        Assert.Equal("Alpha " + p, second.GetProperty("parentName").GetString());
        Assert.False(string.IsNullOrEmpty(second.GetProperty("changedBy").GetString()));
    }
}
