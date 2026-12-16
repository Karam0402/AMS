using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ams.Infrastructure.Logging;
using Ams.Platform.Application.Abstractions;
using Ams.Platform.Application.Retention;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

namespace Ams.IntegrationTests;

/// <summary>Phase 3 step 3: log and audit lists, record history, CSV export and the retention clean-up.</summary>
[Collection(ApiCollection.Name)]
public class LogsAndAuditTests(AmsApiFixture fixture)
{
    private async Task<HttpClient> SignInAsync(string tenant = "LOGS", string user = "admin", string? password = null)
    {
        var client = fixture.Factory.CreateClient();
        return client.WithToken((await client.SignInAsync(tenant, user, password ?? AmsApiFixture.AdminPassword)).Access);
    }

    private static async Task<JsonElement> DataAsync(HttpResponseMessage response)
    {
        var body = await response.ReadEnvelopeAsync();
        Assert.True(response.IsSuccessStatusCode, body.ToString());
        return body.GetProperty("data");
    }

    private Task FlushAsync() => fixture.Factory.Services.GetRequiredService<ExecutionLogWriter>().FlushAsync(CancellationToken.None);

    [Fact]
    public async Task Security_events_and_api_calls_are_listed_newest_first_with_keyset_paging()
    {
        var c = await SignInAsync();
        await c.GetAsync("/api/v1/me");
        await c.GetAsync("/api/v1/me");
        await FlushAsync();

        var security = await DataAsync(await c.GetAsync("/api/v1/platform/logs/security?eventType=LoginSucceeded"));
        Assert.Contains(security.GetProperty("items").EnumerateArray(), e => e.GetProperty("userName").GetString() == "admin");

        var first = await DataAsync(await c.GetAsync("/api/v1/platform/logs/api?pageSize=1"));
        Assert.Single(first.GetProperty("items").EnumerateArray());
        var cursor = first.GetProperty("nextCursor").GetInt64();
        var firstId = first.GetProperty("items")[0].GetProperty("id").GetInt64();
        Assert.Equal(firstId, cursor);

        var second = await DataAsync(await c.GetAsync($"/api/v1/platform/logs/api?pageSize=1&before={cursor}"));
        Assert.True(second.GetProperty("items")[0].GetProperty("id").GetInt64() < firstId);

        var filtered = await DataAsync(await c.GetAsync("/api/v1/platform/logs/api?endpoint=Platform.Me&user=admin&pageSize=500"));
        Assert.All(filtered.GetProperty("items").EnumerateArray(), r => Assert.StartsWith("Platform.Me", r.GetProperty("apiName").GetString(), StringComparison.Ordinal));
        Assert.True(filtered.GetProperty("items").GetArrayLength() >= 2);

        var database = await DataAsync(await c.GetAsync("/api/v1/platform/logs/database?procedure=Security.usp_User_&pageSize=5"));
        Assert.All(database.GetProperty("items").EnumerateArray(), r => Assert.StartsWith("Security.usp_User_", r.GetProperty("procedureName").GetString(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task Business_audit_lists_changes_and_the_history_of_one_record()
    {
        var c = await SignInAsync();
        var code = "AUD" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var saved = await c.PutAsJsonAsync($"/api/v1/platform/roles/{code}", new { name = "Audit role " + code, description = "first", permissions = new[] { "Platform.Users.Read" } });
        Assert.True(saved.IsSuccessStatusCode, (await saved.ReadEnvelopeAsync()).ToString());

        var list = await DataAsync(await c.GetAsync($"/api/v1/platform/audit?module=Platform&entityType=Role&entityId={code}"));
        var row = Assert.Single(list.GetProperty("items").EnumerateArray());
        Assert.Equal("admin", row.GetProperty("userName").GetString());

        var history = await DataAsync(await c.GetAsync($"/api/v1/platform/audit/history?module=Platform&entityType=Role&entityId={code}"));
        Assert.Equal(row.GetProperty("id").GetInt64(), history.GetProperty("items")[0].GetProperty("id").GetInt64());

        // Another tenant sees none of it.
        var acme = await SignInAsync("ACME");
        var other = await DataAsync(await acme.GetAsync($"/api/v1/platform/audit?entityId={code}"));
        Assert.Empty(other.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task Export_returns_csv_and_is_itself_recorded()
    {
        var c = await SignInAsync();
        var response = await c.GetAsync("/api/v1/platform/logs/security/export");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        var csv = await response.Content.ReadAsStringAsync();
        Assert.StartsWith("Time (UTC),User,Event", csv.TrimStart('﻿'), StringComparison.Ordinal);
        Assert.Contains("LoginSucceeded", csv, StringComparison.Ordinal);

        var events = await DataAsync(await c.GetAsync("/api/v1/platform/logs/security?eventType=LogsExported"));
        Assert.Contains(events.GetProperty("items").EnumerateArray(), e => e.GetProperty("detail").GetString()!.StartsWith("Security log", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Bad_ranges_and_missing_permissions_are_refused()
    {
        var c = await SignInAsync();
        var backwards = await c.GetAsync("/api/v1/platform/logs/api?from=2026-02-01&to=2026-01-01");
        Assert.Equal("INVALID_DATE_RANGE", (await backwards.ReadEnvelopeAsync()).ErrorCode());

        var tooLong = await c.GetAsync("/api/v1/platform/logs/api?from=2024-01-01&to=2026-01-01");
        Assert.Equal("DATE_RANGE_TOO_LONG", (await tooLong.ReadEnvelopeAsync()).ErrorCode());

        var reader = await SignInAsync("DEMO", "reader", AmsApiFixture.ReaderPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/v1/platform/logs/api")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/v1/platform/audit")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/v1/platform/audit/export")).StatusCode);
    }

    [Fact]
    public async Task Retention_removes_only_expired_rows_and_records_the_run()
    {
        var t = fixture.Logs.TenantId;
        await fixture.ExecuteAsOwnerAsync(t, """
            IF NOT EXISTS (SELECT 1 FROM Core.TenantSetting WHERE TenantId = SESSION_CONTEXT(N'TenantId'))
                INSERT INTO Core.TenantSetting (TenantId) VALUES (CAST(SESSION_CONTEXT(N'TenantId') AS INT));
            UPDATE Core.TenantSetting SET ApiLogRetentionDays = 30, SecurityLogRetentionDays = 90, AuditRetentionDays = 365
            WHERE TenantId = CAST(SESSION_CONTEXT(N'TenantId') AS INT);
            DECLARE @T INT = CAST(SESSION_CONTEXT(N'TenantId') AS INT);
            INSERT INTO Logging.ApiExecutionLog (TenantId, CorrelationId, ApiName, HttpMethod, Path, RequestAt, ResponseAt, DurationMs, StatusCode, IsSuccess)
            VALUES (@T, 'ret-old', N'Old', 'GET', N'/old', DATEADD(DAY, -45, SYSUTCDATETIME()), DATEADD(DAY, -45, SYSUTCDATETIME()), 1, 200, 1),
                   (@T, 'ret-new', N'New', 'GET', N'/new', DATEADD(DAY, -5, SYSUTCDATETIME()), DATEADD(DAY, -5, SYSUTCDATETIME()), 1, 200, 1);
            INSERT INTO Logging.SecurityEventLog (TenantId, EventType, IsSuccess, CorrelationId, OccurredAt)
            VALUES (@T, 'LoginSucceeded', 1, 'ret-old', DATEADD(DAY, -100, SYSUTCDATETIME())),
                   (@T, 'LoginSucceeded', 1, 'ret-new', DATEADD(DAY, -60, SYSUTCDATETIME()));
            INSERT INTO Logging.BusinessAuditLog (TenantId, Module, EntityType, EntityId, Action, ChangedAt, CorrelationId)
            VALUES (@T, N'Platform', N'Test', N'1', 'Create', DATEADD(DAY, -400, SYSUTCDATETIME()), 'ret-old'),
                   (@T, N'Platform', N'Test', N'2', 'Create', DATEADD(DAY, -300, SYSUTCDATETIME()), 'ret-new');
            """);

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var result = await scope.ServiceProvider.GetRequiredService<RetentionCleanup>()
                .RunTenantNowAsync(new RetentionTenant(t, "LOGS"), CancellationToken.None);
            Assert.Null(result.Error);
            Assert.True(result.Deleted["Api"] >= 1);
            Assert.True(result.Deleted["Security"] >= 1);
            Assert.True(result.Deleted["Audit"] >= 1);
        }

        var remaining = await fixture.ExecuteAsOwnerAsync(t, """
            SELECT CONCAT(
              (SELECT COUNT(*) FROM Logging.ApiExecutionLog WHERE CorrelationId IN ('ret-old', 'ret-new')), ',',
              (SELECT COUNT(*) FROM Logging.SecurityEventLog WHERE CorrelationId IN ('ret-old', 'ret-new')), ',',
              (SELECT COUNT(*) FROM Logging.BusinessAuditLog WHERE CorrelationId IN ('ret-old', 'ret-new')), ',',
              (SELECT COUNT(*) FROM Logging.BusinessAuditLog WHERE CorrelationId = 'ret-new'));
            """);
        Assert.Equal("1,1,1,1", remaining);

        var c = await SignInAsync();
        var status = await DataAsync(await c.GetAsync("/api/v1/platform/logs/retention"));
        Assert.Equal(365, status.GetProperty("settings").GetProperty("auditRetentionDays").GetInt32());
        Assert.Equal("Completed", status.GetProperty("recentRuns")[0].GetProperty("status").GetString());
    }

    [Fact]
    public async Task Audit_rows_inside_the_retention_period_cannot_be_deleted_even_with_the_purge_flag()
    {
        await using var connection = new SqlConnection(fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            EXEC sys.sp_set_session_context @key = N'TenantId', @value = @Tenant;
            EXEC sys.sp_set_session_context @key = N'AmsRetentionPurge', @value = 1;
            INSERT INTO Logging.BusinessAuditLog (TenantId, Module, EntityType, EntityId, Action, CorrelationId)
            VALUES (@Tenant, N'Platform', N'Test', N'9', 'Create', 'ret-guard');
            DELETE FROM Logging.BusinessAuditLog WHERE CorrelationId = 'ret-guard';
            """;
        command.Parameters.AddWithValue("@Tenant", fixture.Logs.TenantId);
        var error = await Assert.ThrowsAsync<SqlException>(() => command.ExecuteNonQueryAsync());
        Assert.Equal(53902, error.Number);
    }
}
