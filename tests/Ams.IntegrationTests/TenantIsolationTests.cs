using System.Net;
using Microsoft.Data.SqlClient;

namespace Ams.IntegrationTests;

[Collection(ApiCollection.Name)]
public class TenantIsolationTests(AmsApiFixture fixture)
{
    [Fact]
    public async Task Each_tenant_sees_only_its_own_users_through_the_api()
    {
        var demo = fixture.Factory.CreateClient();
        var acme = fixture.Factory.CreateClient();
        demo.WithToken((await demo.SignInAsync("DEMO", "admin", AmsApiFixture.AdminPassword)).Access);
        acme.WithToken((await acme.SignInAsync("ACME", "admin", AmsApiFixture.AdminPassword)).Access);

        // Alternate requests so pooled connections are reused across tenants.
        var demoUsers = await (await demo.GetAsync("/api/v1/platform/users")).ReadEnvelopeAsync();
        var acmeUsers = await (await acme.GetAsync("/api/v1/platform/users")).ReadEnvelopeAsync();
        var demoAgain = await (await demo.GetAsync("/api/v1/platform/users")).ReadEnvelopeAsync();

        var demoIds = demoUsers.GetProperty("data").GetProperty("items").EnumerateArray().Select(u => u.GetProperty("publicId").GetGuid()).ToList();
        var acmeIds = acmeUsers.GetProperty("data").GetProperty("items").EnumerateArray().Select(u => u.GetProperty("publicId").GetGuid()).ToList();
        var demoAgainIds = demoAgain.GetProperty("data").GetProperty("items").EnumerateArray().Select(u => u.GetProperty("publicId").GetGuid()).ToList();
        var demoAdmin = await fixture.PublicIdAsync(fixture.Demo);
        var acmeAdmin = await fixture.PublicIdAsync(fixture.Acme);

        Assert.Contains(demoAdmin, demoIds);
        Assert.DoesNotContain(acmeAdmin, demoIds);
        Assert.Equal([acmeAdmin], acmeIds);
        Assert.Equal(demoIds, demoAgainIds);
    }

    [Fact]
    public async Task Row_level_security_hides_other_tenants_even_when_a_procedure_is_asked_for_them()
    {
        await using var connection = new SqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            EXEC sys.sp_set_session_context @key = N'TenantId', @value = @Demo, @read_only = 1;
            EXEC Security.usp_User_GetProfile @TargetUserId = @AcmeUser, @TenantId = @Demo, @UserId = NULL, @CorrelationId = 'it';
            """;
        command.Parameters.AddWithValue("@Demo", fixture.Demo.TenantId);
        command.Parameters.AddWithValue("@AcmeUser", fixture.Acme.UserId);
        await using var reader = await command.ExecuteReaderAsync();

        Assert.False(await reader.ReadAsync());
    }

    [Fact]
    public async Task Procedure_refuses_a_tenant_parameter_that_differs_from_the_connection_tenant()
    {
        await using var connection = new SqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            EXEC sys.sp_set_session_context @key = N'TenantId', @value = @Demo, @read_only = 1;
            EXEC Security.usp_User_List @TenantId = @Acme, @UserId = NULL, @CorrelationId = 'it';
            """;
        command.Parameters.AddWithValue("@Demo", fixture.Demo.TenantId);
        command.Parameters.AddWithValue("@Acme", fixture.Acme.TenantId);

        var error = await Assert.ThrowsAsync<SqlException>(() => command.ExecuteNonQueryAsync());
        Assert.Equal(53001, error.Number);
    }

    [Fact]
    public async Task Tenant_context_cannot_be_changed_once_set_on_a_connection()
    {
        await using var connection = new SqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            EXEC sys.sp_set_session_context @key = N'TenantId', @value = 1, @read_only = 1;
            EXEC sys.sp_set_session_context @key = N'TenantId', @value = 2;
            """;

        await Assert.ThrowsAsync<SqlException>(() => command.ExecuteNonQueryAsync());
    }

    [Fact]
    public async Task Application_login_cannot_read_tables_directly()
    {
        await using var connection = new SqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM Security.UserAccount";

        var error = await Assert.ThrowsAsync<SqlException>(() => command.ExecuteScalarAsync());
        Assert.Equal(229, error.Number); // permission denied
    }

    [Fact]
    public async Task Application_login_cannot_run_provisioning_procedures()
    {
        await using var connection = new SqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "EXEC Admin.usp_Bootstrap_Tenant @TenantCode = 'EVIL', @TenantName = 'x', @AdminUserName = 'x', @AdminDisplayName = 'x', @AdminPasswordHash = 'x'";

        var error = await Assert.ThrowsAsync<SqlException>(() => command.ExecuteNonQueryAsync());
        Assert.Equal(229, error.Number);
    }

    [Fact]
    public async Task Token_tenant_wins_over_anything_in_the_request()
    {
        var client = fixture.Factory.CreateClient();
        client.WithToken((await client.SignInAsync("ACME", "admin", AmsApiFixture.AdminPassword)).Access);
        client.DefaultRequestHeaders.Add("X-Tenant-Id", fixture.Demo.TenantId.ToString(System.Globalization.CultureInfo.InvariantCulture));

        var response = await client.GetAsync("/api/v1/platform/users");
        var ids = (await response.ReadEnvelopeAsync()).GetProperty("data").GetProperty("items").EnumerateArray().Select(u => u.GetProperty("publicId").GetGuid());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([await fixture.PublicIdAsync(fixture.Acme)], ids);
    }
}
