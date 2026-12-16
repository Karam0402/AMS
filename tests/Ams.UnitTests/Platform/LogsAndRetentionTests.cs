using Ams.Platform.Application.Abstractions;
using Ams.Platform.Application.Logs;
using Ams.Platform.Application.Retention;
using Ams.SharedKernel.Context;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Ams.UnitTests.Platform;

public class LogsAndRetentionTests
{
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
    [InlineData("=SUM(A1)", "'=SUM(A1)")]
    [InlineData("-1+2", "'-1+2")]
    [InlineData("@cmd", "'@cmd")]
    [InlineData(null, "")]
    public void Csv_values_are_quoted_and_formulas_neutralised(string? value, string expected) =>
        Assert.Equal(expected, LogCsv.Escape(value));

    [Fact]
    public async Task Missing_dates_mean_the_last_24_hours_and_the_extra_row_becomes_the_cursor()
    {
        var now = new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);
        var repo = Substitute.For<ILogQueryRepository>();
        repo.ListDbLogsAsync(default!, default, default, default, default, default)
            .ReturnsForAnyArgs(new[] { Row(30), Row(20), Row(10) });
        var queries = new LogQueries(repo, Substitute.For<ISecurityEventLogger>(), Substitute.For<IRequestContext>(), new FixedClock(now));

        var page = await queries.ListDbLogsAsync(new DbLogFilter("  ", null, false), new LogWindow(null, null, null, 2), CancellationToken.None);

        Assert.True(page.IsSuccess);
        Assert.Equal([30L, 20L], page.Value.Items.Select(r => r.Id));
        Assert.Equal(20, page.Value.NextCursor);
        Assert.Equal(now.UtcDateTime.AddHours(-24), page.Value.FromUtc);
        await repo.Received(1).ListDbLogsAsync(Arg.Is<DbLogFilter>(f => f.ProcedureName == null), now.UtcDateTime.AddHours(-24), now.UtcDateTime, null, 2, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Page_size_over_the_limit_is_refused()
    {
        var queries = new LogQueries(Substitute.For<ILogQueryRepository>(), Substitute.For<ISecurityEventLogger>(), Substitute.For<IRequestContext>(), TimeProvider.System);
        var page = await queries.ListApiLogsAsync(new ApiLogFilter(null, null, null, null, null, false), new LogWindow(null, null, null, 501), CancellationToken.None);
        Assert.Equal("INVALID_PAGE_SIZE", page.FirstError.Code);
    }

    [Fact]
    public async Task Clean_up_waits_for_the_start_hour_in_the_tenant_time_zone_and_runs_once_a_day()
    {
        // 21:00 UTC is 02:30 the next day in India: due. A tenant in London (21:00) is not.
        var now = new DateTimeOffset(2026, 12, 16, 21, 0, 0, TimeSpan.Zero);
        var repo = Substitute.For<IRetentionRepository>();
        repo.ListTenantsAsync(default).ReturnsForAnyArgs([new RetentionTenant(1, "IN"), new RetentionTenant(2, "UK"), new RetentionTenant(3, "DONE")]);
        repo.GetSettingsAsync(1, default).ReturnsForAnyArgs(ci => (int)ci[0] switch
        {
            1 => Settings("India Standard Time", null),
            2 => Settings("Europe/London", null),
            _ => Settings("Asia/Kolkata", new DateTime(2026, 12, 17)),
        });
        repo.PurgeBatchAsync(default, default!, default, default, default).ReturnsForAnyArgs(0);

        var cleanup = new RetentionCleanup(repo, Options.Create(new RetentionOptions()), new FixedClock(now), NullLogger<RetentionCleanup>.Instance);
        var results = await cleanup.RunDueAsync(CancellationToken.None);

        Assert.All(results, r => Assert.Null(r.Error));
        Assert.Equal(new DateTime(2026, 12, 17, 2, 30, 0), RetentionCleanup.LocalTime(now.UtcDateTime, "India Standard Time"));
        Assert.Equal([true, false, false], results.Select(r => r.Ran));
        await repo.Received(5).PurgeBatchAsync(1, Arg.Any<string>(), new DateOnly(2026, 12, 17), 5000, Arg.Any<CancellationToken>());
        await repo.Received(1).FinishAsync(1, new DateOnly(2026, 12, 17), true, null, Arg.Any<CancellationToken>());
        await repo.DidNotReceive().PurgeBatchAsync(2, Arg.Any<string>(), Arg.Any<DateOnly>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Clean_up_keeps_deleting_while_full_batches_come_back()
    {
        var repo = Substitute.For<IRetentionRepository>();
        repo.GetSettingsAsync(default, default).ReturnsForAnyArgs(Settings("UTC", null));
        repo.PurgeBatchAsync(1, "Api", Arg.Any<DateOnly>(), 100, Arg.Any<CancellationToken>()).Returns(100, 100, 7);
        var cleanup = new RetentionCleanup(repo, Options.Create(new RetentionOptions { BatchSize = 100 }), TimeProvider.System, NullLogger<RetentionCleanup>.Instance);

        var result = await cleanup.RunTenantNowAsync(new RetentionTenant(1, "X"), CancellationToken.None);

        Assert.Equal(207, result.Deleted["Api"]);
    }

    private static DbLogRow Row(long id) => new() { Id = id, ProcedureName = "p", CorrelationId = "c" };

    private static RetentionSettings Settings(string zone, DateTime? lastRun) => new()
    {
        TimeZone = zone,
        ApiLogRetentionDays = 90,
        SecurityLogRetentionDays = 365,
        AuditRetentionDays = 2555,
        LastRunDate = lastRun,
    };
}
