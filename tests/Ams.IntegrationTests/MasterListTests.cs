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

    [Fact]
    public async Task Master_tables_sort_on_any_column_and_history_is_searchable_by_name()
    {
        var c = await AdminAsync();
        var p = Prefix();
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/locations/{p}A", new { name = "Zulu " + p, locationType = "Site", isActive = true }));
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/locations/{p}B", new { name = "Alpha " + p, locationType = "Building", isActive = true }));
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/locations/{p}C", new { name = "Mike " + p, parentCode = p + "A", locationType = "Area", isActive = true }));

        async Task<string> Codes(string sort)
        {
            var items = (await DataAsync(await c.GetAsync($"/api/v1/platform/locations/table?q={p}&{sort}"))).GetProperty("data").GetProperty("items");
            return string.Join(",", items.EnumerateArray().Select(i => i.GetProperty("code").GetString()![p.Length..]));
        }
        Assert.Equal("A,B,C", await Codes(""));
        Assert.Equal("C,B,A", await Codes("sort=code&desc=true"));
        Assert.Equal("B,C,A", await Codes("sort=name"));
        Assert.Equal("A,C,B", await Codes("sort=name&desc=true"));
        Assert.Equal("C,B,A", await Codes("sort=type"));            // Area, Building, Site
        Assert.Equal("A,B,C", await Codes("sort=parent"));          // top level first, then by parent name
        Assert.Equal("A,B,C", await Codes("sort=nonsense"));        // unknown columns fall back to code order

        var from = Uri.EscapeDataString(DateTime.UtcNow.AddDays(-1).ToString("O"));
        var to = Uri.EscapeDataString(DateTime.UtcNow.AddDays(1).ToString("O"));
        async Task<string[]> History(string q)
        {
            var items = (await DataAsync(await c.GetAsync($"/api/v1/platform/audit?module=Platform&entityType=Location&from={from}&to={to}&q={Uri.EscapeDataString(q)}"))).GetProperty("data").GetProperty("items");
            return items.EnumerateArray().Select(i => i.GetProperty("entityId").GetString()!).ToArray();
        }
        Assert.Equal([p + "C"], await History("Mike " + p));    // by name, inside the saved values
        Assert.Equal(3, (await History(p)).Length);              // by code prefix
        Assert.Empty(await History("nothing-like-this-" + p));
    }

    [Fact]
    public async Task Vendors_are_a_core_master_with_the_full_vendor_form_and_a_shared_dropdown()
    {
        var c = await AdminAsync();
        var p = Prefix();
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/locations/{p}L", new { name = "Depot " + p, locationType = "Site", isActive = true }));
        var body = new
        {
            name = "Acme " + p, contactName = "Ana", email = "ana@example.com", phone = "0798", taxNumber = "GST1", registrationNo2 = "PAN2",
            registrationNo3 = "CIN3", addressLine1 = "1 Main St", addressLine2 = "Unit 4", city = "Jaipur", state = "Rajasthan",
            postalCode = "302001", country = "India", rating = 4, isCustomer = true, showInTicketReportedBy = true, createUser = false,
            amount = 1250.50m, locationCode = p + "L", notes = "Preferred", isActive = true,
        };
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/asset/vendors/{p}V", body));

        var v = (await DataAsync(await c.GetAsync($"/api/v1/asset/vendors?search={p}"))).GetProperty("data").GetProperty("items")[0];
        Assert.Equal("PAN2", v.GetProperty("registrationNo2").GetString());
        Assert.Equal("Jaipur", v.GetProperty("city").GetString());
        Assert.Equal(4, v.GetProperty("rating").GetInt32());
        Assert.True(v.GetProperty("isCustomer").GetBoolean());
        Assert.Equal(1250.50m, v.GetProperty("amount").GetDecimal());
        Assert.Equal("Depot " + p, v.GetProperty("locationName").GetString());
        Assert.False(string.IsNullOrEmpty(v.GetProperty("changedBy").GetString()));

        Assert.Equal("UNKNOWN_LOCATION", (await DataAsync(await c.PutAsJsonAsync($"/api/v1/asset/vendors/{p}W", new { name = "X", locationCode = p + "NOPE", isActive = true }), HttpStatusCode.NotFound)).ErrorCode());
        Assert.Equal("INVALID_RATING", (await DataAsync(await c.PutAsJsonAsync($"/api/v1/asset/vendors/{p}W", new { name = "X", rating = 9, isActive = true }), HttpStatusCode.BadRequest)).ErrorCode());

        var list = (await DataAsync(await c.GetAsync($"/api/v1/configuration/lookups/SYS_VENDORS"))).GetProperty("data");
        Assert.Contains(list.GetProperty("items").EnumerateArray(), i => i.GetProperty("code").GetString() == p + "V" && i.GetProperty("hint").GetString() == "Jaipur");
    }

    [Fact]
    public async Task Brands_and_models_are_core_masters_and_a_model_links_a_brand_and_category()
    {
        var c = await AdminAsync();
        var p = Prefix();
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/asset/categories/{p}C", new { name = "Laptops " + p, isActive = true }));

        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/brands/{p}B", new { name = "Dell " + p, description = "Laptops and desktops", isActive = true }));
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/models/{p}M", new { name = "Latitude 5440", brandCode = (p + "B").ToLowerInvariant(), categoryCode = p + "C", modelNumber = "5440", isActive = true }));

        var brand = (await DataAsync(await c.GetAsync("/api/v1/platform/brands"))).GetProperty("data").EnumerateArray().Single(b => b.GetProperty("code").GetString() == p + "B");
        Assert.Equal("Laptops and desktops", brand.GetProperty("description").GetString());
        Assert.False(brand.TryGetProperty("website", out _));
        Assert.Equal(1, brand.GetProperty("modelCount").GetInt32());

        var model = (await DataAsync(await c.GetAsync("/api/v1/platform/models"))).GetProperty("data").EnumerateArray().Single(m => m.GetProperty("code").GetString() == p + "M");
        Assert.Equal("Dell " + p, model.GetProperty("brandName").GetString());
        Assert.Equal("Laptops " + p, model.GetProperty("categoryName").GetString());
        Assert.Equal("UNKNOWN_BRAND", (await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/models/{p}X", new { name = "X", brandCode = p + "NOPE", isActive = true }), HttpStatusCode.NotFound)).ErrorCode());
        Assert.Equal("UNKNOWN_CATEGORY", (await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/models/{p}X", new { name = "X", categoryCode = p + "NOPE", isActive = true }), HttpStatusCode.NotFound)).ErrorCode());

        var stale = model.GetProperty("rowVersion").GetString();
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/models/{p}M", new { name = "Latitude 5450", brandCode = p + "B", isActive = true, rowVersion = stale }));
        Assert.Equal("MODEL_CHANGED", (await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/models/{p}M", new { name = "Old", isActive = true, rowVersion = stale }), HttpStatusCode.Conflict)).ErrorCode());

        foreach (var (list, code, hint) in new[] { ("SYS_BRANDS", p + "B", (string?)null), ("SYS_MODELS", p + "M", "Dell " + p) })
        {
            var items = (await DataAsync(await c.GetAsync($"/api/v1/configuration/lookups/{list}"))).GetProperty("data").GetProperty("items");
            var item = items.EnumerateArray().Single(i => i.GetProperty("code").GetString() == code);
            Assert.Equal(hint, item.TryGetProperty("hint", out var h) && h.ValueKind == System.Text.Json.JsonValueKind.String ? h.GetString() : null);
        }
    }

    [Fact]
    public async Task Tax_groups_and_rates_are_core_masters_and_a_rate_belongs_to_a_group()
    {
        var c = await AdminAsync();
        var p = Prefix();
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/tax-groups/{p}G", new { name = "GST " + p, isActive = true }));
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/tax-rates/{p}R", new { name = "CGST 9% " + p, ratePercent = 9.5m, taxGroupCode = (p + "G").ToLowerInvariant(), isActive = true }));

        var group = (await DataAsync(await c.GetAsync("/api/v1/platform/tax-groups"))).GetProperty("data").EnumerateArray().Single(g => g.GetProperty("code").GetString() == p + "G");
        Assert.Equal("GST " + p, group.GetProperty("name").GetString());
        Assert.Equal(1, group.GetProperty("rateCount").GetInt32());

        var rate = (await DataAsync(await c.GetAsync("/api/v1/platform/tax-rates"))).GetProperty("data").EnumerateArray().Single(r => r.GetProperty("code").GetString() == p + "R");
        Assert.Equal(9.5m, rate.GetProperty("ratePercent").GetDecimal());
        Assert.Equal(p + "G", rate.GetProperty("taxGroupCode").GetString());
        Assert.Equal("GST " + p, rate.GetProperty("taxGroupName").GetString());

        Assert.Equal("UNKNOWN_TAX_GROUP", (await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/tax-rates/{p}X", new { name = "X", ratePercent = 5m, taxGroupCode = p + "NOPE", isActive = true }), HttpStatusCode.NotFound)).ErrorCode());
        Assert.Equal("VALIDATION_FAILED", (await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/tax-rates/{p}X", new { name = "X", ratePercent = 101m, taxGroupCode = p + "G", isActive = true }), HttpStatusCode.BadRequest)).ErrorCode());

        var stale = rate.GetProperty("rowVersion").GetString();
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/tax-rates/{p}R", new { name = "CGST 9%", ratePercent = 9m, taxGroupCode = p + "G", isActive = true, rowVersion = stale }));
        Assert.Equal("TAX_RATE_CHANGED", (await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/tax-rates/{p}R", new { name = "Old", ratePercent = 1m, taxGroupCode = p + "G", isActive = true, rowVersion = stale }), HttpStatusCode.Conflict)).ErrorCode());
    }

    [Fact]
    public async Task Label_templates_keep_their_design_and_one_default_per_source()
    {
        var c = await AdminAsync();
        var p = Prefix();
        const string design = "{\"elements\":[{\"id\":\"a\",\"type\":\"qr\",\"x\":2,\"y\":2,\"w\":20,\"h\":20,\"data\":\"{url}\"}]}";
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/label-templates/{p}A", new { name = "Asset 50x25 " + p, sourceType = "Asset", unit = "mm", width = 50m, height = 25m, layoutJson = "{\"mode\":\"roll\"}", designJson = design, isDefault = true, isActive = true }));
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/label-templates/{p}B", new { name = "Asset 2x1 " + p, sourceType = "Asset", unit = "in", width = 2m, height = 1m, isDefault = true, isActive = true }));

        var list = (await DataAsync(await c.GetAsync("/api/v1/platform/label-templates?source=Asset"))).GetProperty("data").EnumerateArray().ToList();
        var a = list.Single(t => t.GetProperty("code").GetString() == p + "A");
        var b = list.Single(t => t.GetProperty("code").GetString() == p + "B");
        Assert.False(a.GetProperty("isDefault").GetBoolean());
        Assert.True(b.GetProperty("isDefault").GetBoolean());
        Assert.Contains("\"qr\"", a.GetProperty("designJson").GetString());
        Assert.Equal("in", b.GetProperty("unit").GetString());

        Assert.Equal("SOURCE_LOCKED", (await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/label-templates/{p}A", new { name = "X", sourceType = "Location", unit = "mm", width = 50m, height = 25m, isActive = true }), HttpStatusCode.Conflict)).ErrorCode());
        Assert.Equal("UNKNOWN_FORM", (await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/label-templates/{p}F", new { name = "X", sourceType = "Form", formCode = p + "NOPE", unit = "mm", width = 50m, height = 25m, isActive = true }), HttpStatusCode.NotFound)).ErrorCode());
        Assert.Equal("INVALID_UNIT", (await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/label-templates/{p}Z", new { name = "X", sourceType = "Asset", unit = "cm", width = 50m, height = 25m, isActive = true }), HttpStatusCode.BadRequest)).ErrorCode());

        var stale = a.GetProperty("rowVersion").GetString();
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/label-templates/{p}A", new { name = "Asset 50x25", sourceType = "Asset", unit = "mm", width = 50m, height = 25m, designJson = design, isActive = true, rowVersion = stale }));
        Assert.Equal("TEMPLATE_CHANGED", (await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/label-templates/{p}A", new { name = "Old", sourceType = "Asset", unit = "mm", width = 50m, height = 25m, isActive = true, rowVersion = stale }), HttpStatusCode.Conflict)).ErrorCode());
    }
}
