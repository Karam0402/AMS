using Ams.Infrastructure.Logging;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

namespace Ams.IntegrationTests;

[Collection(ApiCollection.Name)]
public class LoggingTests(AmsApiFixture fixture)
{
    [Fact]
    public async Task One_correlation_id_traces_api_and_database_calls_with_secrets_masked()
    {
        var correlationId = "it-" + Guid.NewGuid().ToString("N");
        var client = fixture.Factory.CreateClient();
        var login = await client.LoginAsync("DEMO", "admin", AmsApiFixture.AdminPassword, correlationId);
        var token = (await login.ReadEnvelopeAsync()).GetProperty("data").GetProperty("accessToken").GetString()!;

        await fixture.Factory.Services.GetRequiredService<ExecutionLogWriter>().FlushAsync(CancellationToken.None);
        var trace = (await (await client.WithToken(token).GetAsync($"/api/v1/platform/logs/trace/{correlationId}")).ReadEnvelopeAsync()).GetProperty("data");

        var api = Assert.Single(trace.GetProperty("apiCalls").EnumerateArray());
        Assert.Equal("Platform.Auth.Login", api.GetProperty("apiName").GetString());
        Assert.Equal("Platform", api.GetProperty("module").GetString());
        var payload = api.GetProperty("requestPayload").GetString()!;
        Assert.Contains("\"password\":\"***\"", payload, StringComparison.Ordinal);
        Assert.DoesNotContain(AmsApiFixture.AdminPassword, payload, StringComparison.Ordinal);

        var procedures = trace.GetProperty("databaseCalls").EnumerateArray().Select(d => d.GetProperty("procedureName").GetString()).ToList();
        Assert.Contains("Security.usp_User_GetForLogin", procedures);
        Assert.Contains("Security.usp_RefreshToken_Create", procedures);
        Assert.All(trace.GetProperty("databaseCalls").EnumerateArray(), d => Assert.Equal("Platform.Auth.Login", d.GetProperty("apiIdentifier").GetString()));

        Assert.Contains(trace.GetProperty("securityEvents").EnumerateArray(), e => e.GetProperty("eventType").GetString() == "LoginSucceeded");
    }

    [Fact]
    public async Task Security_history_cannot_be_altered_even_by_the_database_owner()
    {
        await using var connection = new SqlConnection(fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE Logging.SecurityEventLog SET Detail = 'tampered'";

        var error = await Assert.ThrowsAsync<SqlException>(() => command.ExecuteNonQueryAsync());
        Assert.Equal(53901, error.Number);
    }

    [Fact]
    public async Task Business_audit_rows_are_immutable()
    {
        await using var connection = new SqlConnection(fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            EXEC sys.sp_set_session_context @key = N'TenantId', @value = @Tenant;
            EXEC Logging.usp_BusinessAudit_Insert @Module = 'Platform', @EntityType = 'Test', @EntityId = '1', @Action = 'Create',
                 @NewValues = N'{"a":1}', @TenantId = @Tenant, @UserId = NULL, @CorrelationId = 'it-audit';
            DELETE FROM Logging.BusinessAuditLog WHERE CorrelationId = 'it-audit';
            """;
        command.Parameters.AddWithValue("@Tenant", fixture.Demo.TenantId);

        var error = await Assert.ThrowsAsync<SqlException>(() => command.ExecuteNonQueryAsync());
        Assert.Equal(53900, error.Number);
    }
}
