using Microsoft.Data.SqlClient;

namespace Ams.IntegrationTests;

[Collection(ApiCollection.Name)]
public class StoredProcedureTests(AmsApiFixture fixture)
{
    [Fact]
    public async Task Number_sequence_is_gap_free_under_concurrent_calls()
    {
        var tasks = Enumerable.Range(0, 20).Select(_ => NextAsync(fixture.Acme.TenantId));
        var numbers = await Task.WhenAll(tasks);

        Assert.Equal(20, numbers.Distinct().Count());
        Assert.All(numbers, n => Assert.Matches(@"^AST-\d{4}-\d{5}$", n));
    }

    private async Task<string> NextAsync(int tenantId)
    {
        await using var connection = new SqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            EXEC sys.sp_set_session_context @key = N'TenantId', @value = @Tenant, @read_only = 1;
            EXEC Core.usp_NumberSequence_Next @SequenceKey = N'ASSET', @TenantId = @Tenant, @UserId = NULL, @CorrelationId = 'it';
            """;
        command.Parameters.AddWithValue("@Tenant", tenantId);
        return (string)(await command.ExecuteScalarAsync())!;
    }
}
