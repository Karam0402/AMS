using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Ams.IntegrationTests;

/// <summary>Phase 2 step 1: forms, versioned publishing, dropdown lists and records, end to end against SQL Server.</summary>
[Collection(ApiCollection.Name)]
public class FormBuilderTests(AmsApiFixture fixture)
{
    private static object LaptopDefinition(bool withWarranty = false) => new
    {
        sections = new[] { new { code = "GENERAL", title = "General", columns = 2, sortOrder = 1 } },
        fields = new List<object>
        {
            new { code = "SerialNo", label = "Serial number", type = "text", section = "GENERAL", sortOrder = 1, required = true, unique = true, searchable = true, rules = new { maxLength = 40 } },
            new { code = "Model", label = "Model", type = "text", section = "GENERAL", sortOrder = 2, required = true, searchable = true },
            new { code = "Status", label = "Status", type = "dropdown", section = "GENERAL", sortOrder = 3, required = true, lookupList = "LAPTOP_STATUS", defaultValue = "IN_STOCK" },
            new { code = "AssignedTo", label = "Assigned to", type = "text", section = "GENERAL", sortOrder = 4, requiredWhen = new { field = "Status", @in = new[] { "ASSIGNED" } } },
            new { code = "PurchaseDate", label = "Purchase date", type = "date", section = "GENERAL", sortOrder = 5 },
            new { code = "Cost", label = "Cost", type = "decimal", section = "GENERAL", sortOrder = 6, rules = new { min = 0 } },
        }.Concat(withWarranty ? [new { code = "WarrantyMonths", label = "Warranty (months)", type = "number", sortOrder = 7 }] : []).ToList(),
    };

    /// <summary>Record data keyed by exact field code (anonymous objects would be camel-cased by the JSON client).</summary>
    internal static Dictionary<string, object?> Fields(params (string Code, object? Value)[] values) =>
        values.ToDictionary(v => v.Code, v => v.Value);

    private async Task<HttpClient> AdminAsync(string tenant = "DEMO")
    {
        var client = fixture.Factory.CreateClient();
        return client.WithToken((await client.SignInAsync(tenant, "admin", AmsApiFixture.AdminPassword)).Access);
    }

    internal static async Task<JsonElement> DataAsync(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.ReadEnvelopeAsync();
        Assert.True(response.StatusCode == expected, $"Expected {expected}, got {(int)response.StatusCode}: {body}");
        return body;
    }

    /// <summary>Creates the status list and a published LAPTOP-style form with a unique code per test.</summary>
    internal static async Task<string> PublishLaptopFormAsync(HttpClient admin)
    {
        await DataAsync(await admin.PutAsJsonAsync("/api/v1/configuration/lookups/LAPTOP_STATUS", new
        {
            name = "Laptop status",
            items = new[] { new { code = "IN_STOCK", label = "In stock" }, new { code = "ASSIGNED", label = "Assigned" }, new { code = "RETIRED", label = "Retired" } },
        }));

        var code = "LAPTOP_" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        await DataAsync(await admin.PostAsJsonAsync("/api/v1/configuration/forms", new { code, name = "Laptop", module = "Asset", definition = LaptopDefinition() }));
        await DataAsync(await admin.PostAsJsonAsync($"/api/v1/configuration/forms/{code}/publish", new { }));
        return code;
    }

    [Fact]
    public async Task Published_form_accepts_valid_records_and_tracks_every_change()
    {
        var admin = await AdminAsync();
        var code = await PublishLaptopFormAsync(admin);

        var created = (await DataAsync(await admin.PostAsJsonAsync($"/api/v1/forms/{code}/records", new
        {
            data = Fields(("SerialNo", " SN-1001 "), ("Model", "ThinkPad T14"), ("PurchaseDate", "2026-03-01"), ("Cost", "1250.50")),
        }))).GetProperty("data");

        Assert.Equal($"{code}-00001", created.GetProperty("recordNo").GetString());
        var data = created.GetProperty("data");
        Assert.Equal("SN-1001", data.GetProperty("SerialNo").GetString());          // trimmed
        Assert.Equal("IN_STOCK", data.GetProperty("Status").GetString());          // default applied
        Assert.Equal(1250.50m, data.GetProperty("Cost").GetDecimal());              // converted to a number
        var id = created.GetProperty("id").GetGuid();

        var search = await DataAsync(await admin.GetAsync($"/api/v1/forms/{code}/records?search=thinkpad"));
        Assert.Equal(1, search.GetProperty("meta").GetProperty("total").GetInt64());

        var updated = (await DataAsync(await admin.PutAsJsonAsync($"/api/v1/forms/{code}/records/{id}", new
        {
            data = Fields(("SerialNo", "SN-1001"), ("Model", "ThinkPad T14"), ("Status", "ASSIGNED"), ("AssignedTo", "Priya")),
            rowVersion = created.GetProperty("rowVersion").GetString(),
        }))).GetProperty("data");
        Assert.Equal("Priya", updated.GetProperty("data").GetProperty("AssignedTo").GetString());

        // Saving with the old row version means someone else saved first.
        var stale = await admin.PutAsJsonAsync($"/api/v1/forms/{code}/records/{id}", new
        {
            data = Fields(("SerialNo", "SN-1001"), ("Model", "Old copy"), ("Status", "IN_STOCK")),
            rowVersion = created.GetProperty("rowVersion").GetString(),
        });
        Assert.Equal("RECORD_CHANGED", (await DataAsync(stale, HttpStatusCode.Conflict)).ErrorCode());

        var history = (await DataAsync(await admin.GetAsync($"/api/v1/forms/{code}/records/{id}/history"))).GetProperty("data");
        Assert.Equal(["Update", "Create"], history.EnumerateArray().Select(h => h.GetProperty("changeType").GetString()));

        var delete = await admin.DeleteAsync($"/api/v1/forms/{code}/records/{id}?rowVersion={Uri.EscapeDataString(updated.GetProperty("rowVersion").GetString()!)}");
        await DataAsync(delete);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/forms/{code}/records/{id}")).StatusCode);
    }

    [Fact]
    public async Task Invalid_record_data_returns_every_problem_by_field()
    {
        var admin = await AdminAsync();
        var code = await PublishLaptopFormAsync(admin);

        var response = await admin.PostAsJsonAsync($"/api/v1/forms/{code}/records", new
        {
            data = Fields(("Model", "X1"), ("Status", "ASSIGNED"), ("Cost", -5), ("PurchaseDate", "01/03/2026"), ("Colour", "red")),
        });
        var body = await DataAsync(response, HttpStatusCode.BadRequest);
        var fields = body.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("field").GetString()).ToHashSet();

        Assert.Contains("data.Colour", fields);        // unknown field
        Assert.Contains("data.SerialNo", fields);      // required
        Assert.Contains("data.AssignedTo", fields);    // required when Status = ASSIGNED
        Assert.Contains("data.Cost", fields);          // below minimum
        Assert.Contains("data.PurchaseDate", fields);  // wrong date format
    }

    [Fact]
    public async Task Unique_fields_are_enforced_and_freed_when_a_record_is_deleted()
    {
        var admin = await AdminAsync();
        var code = await PublishLaptopFormAsync(admin);
        var first = (await DataAsync(await admin.PostAsJsonAsync($"/api/v1/forms/{code}/records", new { data = Fields(("SerialNo", "DUP-1"), ("Model", "A")) }))).GetProperty("data");

        var duplicate = await admin.PostAsJsonAsync($"/api/v1/forms/{code}/records", new { data = Fields(("SerialNo", "dup-1"), ("Model", "B")) });
        Assert.Equal("DUPLICATE_VALUE", (await DataAsync(duplicate, HttpStatusCode.Conflict)).ErrorCode());

        await DataAsync(await admin.DeleteAsync($"/api/v1/forms/{code}/records/{first.GetProperty("id").GetGuid()}?rowVersion={Uri.EscapeDataString(first.GetProperty("rowVersion").GetString()!)}"));
        await DataAsync(await admin.PostAsJsonAsync($"/api/v1/forms/{code}/records", new { data = Fields(("SerialNo", "DUP-1"), ("Model", "C")) }));
    }

    [Fact]
    public async Task Publishing_checks_the_draft_and_protects_published_fields()
    {
        var admin = await AdminAsync();
        var code = "BAD_" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        await DataAsync(await admin.PostAsJsonAsync("/api/v1/configuration/forms", new
        {
            code,
            name = "Broken",
            definition = new { fields = new[] { new { code = "Kind", label = "Kind", type = "dropdown" }, new { code = "kind", label = "Again", type = "text" } } },
        }));

        var refused = await DataAsync(await admin.PostAsJsonAsync($"/api/v1/configuration/forms/{code}/publish", new { }), HttpStatusCode.BadRequest);
        var codes = refused.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("code").GetString()).ToList();
        Assert.Contains("LOOKUP_LIST_REQUIRED", codes);
        Assert.Contains("DUPLICATE_FIELD_CODE", codes);

        // A published form: version 2 may add fields but not drop one.
        var laptop = await PublishLaptopFormAsync(admin);
        var draft = await DataAsync(await admin.PutAsJsonAsync($"/api/v1/configuration/forms/{laptop}/draft", new
        {
            name = "Laptop",
            definition = new { fields = new[] { new { code = "SerialNo", label = "Serial number", type = "text" } } },
        }));
        Assert.Equal(2, draft.GetProperty("data").GetProperty("versionNo").GetInt32());
        var removal = await DataAsync(await admin.PostAsJsonAsync($"/api/v1/configuration/forms/{laptop}/publish", new { }), HttpStatusCode.BadRequest);
        Assert.Contains("FIELD_REMOVED", removal.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("code").GetString()));

        var saved = await DataAsync(await admin.PutAsJsonAsync($"/api/v1/configuration/forms/{laptop}/draft", new { name = "Laptop", module = "Asset", definition = LaptopDefinition(withWarranty: true) }));
        var published = await DataAsync(await admin.PostAsJsonAsync($"/api/v1/configuration/forms/{laptop}/publish", new { rowVersion = saved.GetProperty("data").GetProperty("rowVersion").GetString() }));
        Assert.Equal(2, published.GetProperty("data").GetProperty("versionNo").GetInt32());

        var details = (await DataAsync(await admin.GetAsync($"/api/v1/configuration/forms/{laptop}"))).GetProperty("data");
        Assert.Equal(["Published", "Retired"], details.GetProperty("versions").EnumerateArray().Select(v => v.GetProperty("status").GetString()));
    }

    [Fact]
    public async Task Saving_a_draft_with_an_old_row_version_is_refused()
    {
        var admin = await AdminAsync();
        var code = "DRAFT_" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var created = (await DataAsync(await admin.PostAsJsonAsync("/api/v1/configuration/forms", new { code, name = "Draft test" }))).GetProperty("data");
        var original = created.GetProperty("rowVersion").GetString();

        await DataAsync(await admin.PutAsJsonAsync($"/api/v1/configuration/forms/{code}/draft", new { name = "First", definition = new { fields = Array.Empty<object>() }, rowVersion = original }));
        var second = await admin.PutAsJsonAsync($"/api/v1/configuration/forms/{code}/draft", new { name = "Second", definition = new { fields = Array.Empty<object>() }, rowVersion = original });

        Assert.Equal("DRAFT_CHANGED", (await DataAsync(second, HttpStatusCode.Conflict)).ErrorCode());
    }

    [Fact]
    public async Task Users_without_form_permissions_are_refused()
    {
        var admin = await AdminAsync();
        var code = await PublishLaptopFormAsync(admin);
        var reader = fixture.Factory.CreateClient();
        reader.WithToken((await reader.SignInAsync("DEMO", "reader", AmsApiFixture.ReaderPassword)).Access);

        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/v1/configuration/forms")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync($"/api/v1/forms/{code}/records")).StatusCode);
        var create = await reader.PostAsJsonAsync($"/api/v1/forms/{code}/records", new { data = Fields(("SerialNo", "R-1"), ("Model", "A")) });
        Assert.Equal("PERMISSION_DENIED", (await DataAsync(create, HttpStatusCode.Forbidden)).ErrorCode());
    }

    [Fact]
    public async Task Forms_and_records_are_invisible_to_other_tenants()
    {
        var demo = await AdminAsync("DEMO");
        var code = await PublishLaptopFormAsync(demo);
        await DataAsync(await demo.PostAsJsonAsync($"/api/v1/forms/{code}/records", new { data = Fields(("SerialNo", "T-1"), ("Model", "A")) }));

        var acme = await AdminAsync("ACME");
        Assert.Equal(HttpStatusCode.NotFound, (await acme.GetAsync($"/api/v1/configuration/forms/{code}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await acme.GetAsync($"/api/v1/forms/{code}/records")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await acme.GetAsync("/api/v1/configuration/lookups/LAPTOP_STATUS")).StatusCode);
    }
}
