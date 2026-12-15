using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using static Ams.IntegrationTests.FormBuilderTests;

namespace Ams.IntegrationTests;

/// <summary>Phase 2 step 2: the approved procedure registry, endpoint designer and /dyn runtime.</summary>
[Collection(ApiCollection.Name)]
public class DynamicApiTests(AmsApiFixture fixture)
{
    private static string NewCode(string prefix) => prefix + "-" + Guid.NewGuid().ToString("N")[..6];

    private async Task<HttpClient> AdminAsync(string tenant = "DEMO")
    {
        var client = fixture.Factory.CreateClient();
        return client.WithToken((await client.SignInAsync(tenant, "admin", AmsApiFixture.AdminPassword)).Access);
    }

    private static async Task<string> PublishEndpointAsync(HttpClient admin, string code, object definition)
    {
        await DataAsync(await admin.PostAsJsonAsync("/api/v1/configuration/endpoints", new { code, name = code, definition }));
        await DataAsync(await admin.PostAsJsonAsync($"/api/v1/configuration/endpoints/{code}/publish", new { }));
        return code;
    }

    private async Task ExecuteAsOwnerAsync(string sql)
    {
        await using var connection = new SqlConnection(fixture.OwnerConnectionString);
        await connection.OpenAsync();
        foreach (var batch in sql.Split("\nGO\n", StringSplitOptions.RemoveEmptyEntries))
        {
            await using var command = connection.CreateCommand();
            command.CommandText = batch;
            await command.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task Shipped_procedures_are_approved_and_match_their_signatures()
    {
        var admin = await AdminAsync();
        var procedures = (await DataAsync(await admin.GetAsync("/api/v1/configuration/procedures"))).GetProperty("data");

        var list = procedures.EnumerateArray().Single(p => p.GetProperty("name").GetString() == "Data.usp_FormRecord_List");
        Assert.True(list.GetProperty("isAvailable").GetBoolean());
        Assert.Equal("Paged", list.GetProperty("resultShape").GetString());
    }

    [Fact]
    public async Task A_published_endpoint_serves_paged_and_single_results()
    {
        var admin = await AdminAsync();
        var form = await PublishLaptopFormAsync(admin);
        var record = (await DataAsync(await admin.PostAsJsonAsync($"/api/v1/forms/{form}/records", new { data = Fields(("SerialNo", "DYN-1"), ("Model", "Latitude")) }))).GetProperty("data");
        await DataAsync(await admin.PostAsJsonAsync($"/api/v1/forms/{form}/records", new { data = Fields(("SerialNo", "DYN-2"), ("Model", "Precision")) }));

        var list = await PublishEndpointAsync(admin, NewCode("laptops"), new
        {
            method = "GET",
            procedure = "Data.usp_FormRecord_List",
            parameters = new object[]
            {
                new { name = "FormCode", source = "constant", value = form },
                new { name = "Search", source = "query", key = "q" },
                new { name = "PageNumber", source = "query", key = "page" },
                new { name = "PageSize", source = "query", key = "size" },
            },
        });
        var one = await PublishEndpointAsync(admin, NewCode("laptop"), new
        {
            method = "GET",
            procedure = "Data.usp_FormRecord_Get",
            parameters = new object[] { new { name = "FormCode", source = "constant", value = form }, new { name = "RecordId", source = "route" } },
        });

        var page = await DataAsync(await admin.GetAsync($"/api/v1/dyn/{list}?q=latitude&page=1&size=10"));
        Assert.Equal(1, page.GetProperty("meta").GetProperty("total").GetInt64());
        Assert.Equal("DYN-1", JsonDocument.Parse(page.GetProperty("data")[0].GetProperty("DataJson").GetString()!).RootElement.GetProperty("SerialNo").GetString());

        var single = await DataAsync(await admin.GetAsync($"/api/v1/dyn/{one}/{record.GetProperty("id").GetGuid()}"));
        Assert.Equal(record.GetProperty("recordNo").GetString(), single.GetProperty("data").GetProperty("RecordNo").GetString());

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/dyn/{one}/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal("INVALID_VALUE", (await DataAsync(await admin.GetAsync($"/api/v1/dyn/{one}/not-a-guid"), HttpStatusCode.BadRequest)).ErrorCode());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync($"/api/v1/dyn/{one}", new { })).StatusCode); // wrong method
    }

    [Fact]
    public async Task Publishing_refuses_endpoints_that_break_the_rules()
    {
        var admin = await AdminAsync();
        var bad = NewCode("bad");
        await DataAsync(await admin.PostAsJsonAsync("/api/v1/configuration/endpoints", new
        {
            code = bad,
            name = "Bad",
            definition = new
            {
                method = "GET",
                procedure = "Data.usp_FormRecord_Get",
                parameters = new object[]
                {
                    new { name = "TenantId", source = "query", key = "tenant" },
                    new { name = "RecordId", source = "body", key = "id" },
                },
            },
        }));
        var refused = await DataAsync(await admin.PostAsJsonAsync($"/api/v1/configuration/endpoints/{bad}/publish", new { }), HttpStatusCode.BadRequest);
        var codes = refused.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("code").GetString()).ToList();
        Assert.Contains("INJECTED_PARAMETER", codes);
        Assert.Contains("NO_BODY", codes);
        Assert.Contains("REQUIRED_PARAMETER_UNMAPPED", codes); // FormCode

        var sneaky = NewCode("sneaky");
        await DataAsync(await admin.PostAsJsonAsync("/api/v1/configuration/endpoints", new { code = sneaky, name = "Sneaky", definition = new { method = "POST", procedure = "Admin.usp_Bootstrap_Tenant" } }));
        var notApproved = await DataAsync(await admin.PostAsJsonAsync($"/api/v1/configuration/endpoints/{sneaky}/publish", new { }), HttpStatusCode.BadRequest);
        Assert.Equal("PROCEDURE_NOT_APPROVED", notApproved.ErrorCode());
    }

    [Fact]
    public async Task Write_endpoints_check_the_body_against_a_form_before_calling_the_procedure()
    {
        // A DBA approves a write procedure through a migration script; this test does the same through the owner login.
        await ExecuteAsOwnerAsync("""
            CREATE OR ALTER PROCEDURE Data.usp_IT_Echo
                @Payload NVARCHAR(MAX), @Model NVARCHAR(100), @TenantId INT, @UserId BIGINT, @CorrelationId VARCHAR(64)
            AS
            BEGIN
                SET NOCOUNT ON;
                IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
                    THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
                SELECT @Model AS Model, JSON_VALUE(@Payload, '$.Status') AS Status, @TenantId AS TenantId;
            END;
            GO
            IF NOT EXISTS (SELECT 1 FROM Configuration.ApprovedProcedure WHERE SchemaName = N'Data' AND ProcedureName = N'usp_IT_Echo')
            BEGIN
                INSERT INTO Configuration.ApprovedProcedure (SchemaName, ProcedureName, Description, Kind, ResultShape, ApprovedBy)
                VALUES (N'Data', N'usp_IT_Echo', N'Test echo', 'Write', 'Single', N'integration test');
                INSERT INTO Configuration.ApprovedProcedureParam (ApprovedProcedureId, ParamName, SqlType, MaxLength, IsRequired, SortOrder)
                VALUES (SCOPE_IDENTITY(), N'Payload', 'nvarchar', NULL, 1, 1), (IDENT_CURRENT('Configuration.ApprovedProcedure'), N'Model', 'nvarchar', 100, 1, 2);
            END;
            """.Replace("\r\n", "\n", StringComparison.Ordinal));

        var admin = await AdminAsync();
        var form = await PublishLaptopFormAsync(admin);
        var echo = await PublishEndpointAsync(admin, NewCode("echo"), new
        {
            method = "POST",
            procedure = "Data.usp_IT_Echo",
            formCode = form,
            parameters = new object[] { new { name = "Payload", source = "bodyJson" }, new { name = "Model", source = "body", key = "Model" } },
        });

        var ok = await DataAsync(await admin.PostAsJsonAsync($"/api/v1/dyn/{echo}", Fields(("SerialNo", "E-1"), ("Model", "  Surface  "))));
        Assert.Equal("Surface", ok.GetProperty("data").GetProperty("Model").GetString());        // normalised by the form
        Assert.Equal("IN_STOCK", ok.GetProperty("data").GetProperty("Status").GetString());      // form default applied
        Assert.Equal(fixture.Demo.TenantId, ok.GetProperty("data").GetProperty("TenantId").GetInt32()); // injected, not from the request

        var refused = await DataAsync(await admin.PostAsJsonAsync($"/api/v1/dyn/{echo}", Fields(("Model", "X"), ("Hack", "1"))), HttpStatusCode.BadRequest);
        Assert.Contains("data.Hack", refused.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("field").GetString()));
    }

    [Fact]
    public async Task Callers_need_the_endpoint_permission_and_other_tenants_see_nothing()
    {
        var admin = await AdminAsync();
        var form = await PublishLaptopFormAsync(admin);
        var code = await PublishEndpointAsync(admin, NewCode("guarded"), new
        {
            method = "GET",
            procedure = "Data.usp_FormRecord_List",
            parameters = new object[] { new { name = "FormCode", source = "constant", value = form } },
        });

        var reader = fixture.Factory.CreateClient();
        reader.WithToken((await reader.SignInAsync("DEMO", "reader", AmsApiFixture.ReaderPassword)).Access);
        Assert.Equal("PERMISSION_DENIED", (await DataAsync(await reader.GetAsync($"/api/v1/dyn/{code}"), HttpStatusCode.Forbidden)).ErrorCode());

        var acme = await AdminAsync("ACME");
        Assert.Equal(HttpStatusCode.NotFound, (await acme.GetAsync($"/api/v1/dyn/{code}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await fixture.Factory.CreateClient().GetAsync($"/api/v1/dyn/{code}")).StatusCode);
    }

    [Fact]
    public async Task Rate_limits_apply_per_endpoint()
    {
        var admin = await AdminAsync();
        var form = await PublishLaptopFormAsync(admin);
        var code = await PublishEndpointAsync(admin, NewCode("limited"), new
        {
            method = "GET",
            procedure = "Data.usp_FormRecord_List",
            rateLimitPerMinute = 2,
            parameters = new object[] { new { name = "FormCode", source = "constant", value = form } },
        });

        await DataAsync(await admin.GetAsync($"/api/v1/dyn/{code}"));
        await DataAsync(await admin.GetAsync($"/api/v1/dyn/{code}"));
        Assert.Equal("RATE_LIMITED", (await DataAsync(await admin.GetAsync($"/api/v1/dyn/{code}"), HttpStatusCode.TooManyRequests)).ErrorCode());
    }
}
