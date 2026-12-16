using Ams.Platform.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ams.Platform.Application.Retention;

public sealed class RetentionOptions
{
    public const string SectionName = "Retention";

    /// <summary>Turn the nightly clean-up off (for example on a reporting copy of the database).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Local hour (tenant time zone) from which tonight's clean-up may start.</summary>
    public int StartHour { get; set; } = 2;

    /// <summary>Hours after <see cref="StartHour"/> during which the clean-up may start. A tenant that missed a whole day catches up at the next check.</summary>
    public int WindowHours { get; set; } = 4;

    /// <summary>Rows deleted per statement. Small batches keep locks and the transaction log short.</summary>
    public int BatchSize { get; set; } = 5000;

    /// <summary>Upper bound on batches per log kind per night, so a huge backlog is spread over several nights.</summary>
    public int MaxBatchesPerKind { get; set; } = 400;

    public int CheckIntervalMinutes { get; set; } = 15;
}

public sealed record RetentionTenantResult(int TenantId, string Code, bool Ran, IReadOnlyDictionary<string, long> Deleted, string? Error);

/// <summary>
/// The nightly log clean-up. For each tenant whose local time has passed the start hour and whose clean-up has not
/// finished today, deletes expired API, database and client logs, security events and business audit, in batches.
/// What counts as expired is decided in the database from the tenant's settings, never here.
/// </summary>
public sealed partial class RetentionCleanup(IRetentionRepository repository, IOptions<RetentionOptions> options, TimeProvider clock, ILogger<RetentionCleanup> logger)
{
    public static readonly string[] Kinds = ["Api", "Db", "Client", "Security", "Audit"];

    public async Task<IReadOnlyList<RetentionTenantResult>> RunDueAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var results = new List<RetentionTenantResult>();
        var nowUtc = clock.GetUtcNow().UtcDateTime;

        foreach (var tenant in await repository.ListTenantsAsync(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            results.Add(await RunTenantAsync(tenant, nowUtc, settings, force: false, cancellationToken).ConfigureAwait(false));
        }

        if (nowUtc.Hour >= settings.StartHour)
        {
            foreach (var kind in Kinds.Where(k => k != "Audit"))
            {
                for (var i = 0; i < 20; i++)
                {
                    var deleted = await repository.PurgeUnassignedBatchAsync(kind, settings.BatchSize, cancellationToken).ConfigureAwait(false);
                    if (deleted < settings.BatchSize)
                    {
                        break;
                    }
                }
            }
        }

        return results;
    }

    /// <summary>Runs one tenant now, whatever the hour (used by tests and by an operator).</summary>
    public Task<RetentionTenantResult> RunTenantNowAsync(RetentionTenant tenant, CancellationToken cancellationToken) =>
        RunTenantAsync(tenant, clock.GetUtcNow().UtcDateTime, options.Value, force: true, cancellationToken);

    /// <summary>The tenant's local date and hour; unknown time zones fall back to UTC.</summary>
    public static DateTime LocalTime(DateTime utc, string timeZone)
    {
        var zone = FindZone(timeZone);
        return zone is null ? utc : TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);
    }

    /// <summary>Old IANA names that ICU still returns but slim tzdata packages no longer ship.</summary>
    private static readonly Dictionary<string, string> RenamedZones = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Asia/Calcutta"] = "Asia/Kolkata",
        ["Asia/Katmandu"] = "Asia/Kathmandu",
        ["Asia/Rangoon"] = "Asia/Yangon",
        ["Asia/Saigon"] = "Asia/Ho_Chi_Minh",
        ["Europe/Kiev"] = "Europe/Kyiv",
    };

    /// <summary>Finds a zone by Windows or IANA name, converting between the two when the system knows only one kind.</summary>
    private static TimeZoneInfo? FindZone(string id)
    {
        var iana = TimeZoneInfo.TryConvertWindowsIdToIanaId(id, out var converted) ? converted : null;
        foreach (var candidate in new[]
        {
            id,
            iana,
            iana is not null && RenamedZones.TryGetValue(iana, out var renamed) ? renamed : null,
            RenamedZones.TryGetValue(id, out var renamedId) ? renamedId : null,
            TimeZoneInfo.TryConvertIanaIdToWindowsId(id, out var windows) ? windows : null,
        })
        {
            if (candidate is not null && TimeZoneInfo.TryFindSystemTimeZoneById(candidate, out var zone))
            {
                return zone;
            }
        }

        return null;
    }

    private async Task<RetentionTenantResult> RunTenantAsync(RetentionTenant tenant, DateTime nowUtc, RetentionOptions settings, bool force, CancellationToken cancellationToken)
    {
        var deleted = Kinds.ToDictionary(k => k, _ => 0L, StringComparer.Ordinal);
        DateOnly runDate = default;
        try
        {
            var tenantSettings = await repository.GetSettingsAsync(tenant.TenantId, cancellationToken).ConfigureAwait(false);
            var local = LocalTime(nowUtc, tenantSettings.TimeZone);
            runDate = DateOnly.FromDateTime(local);
            var lastRun = tenantSettings.LastRunDate is DateTime last ? DateOnly.FromDateTime(last) : (DateOnly?)null;
            var doneToday = lastRun >= runDate;
            var inWindow = local.Hour >= settings.StartHour && local.Hour < settings.StartHour + settings.WindowHours;
            var missedADay = lastRun < runDate.AddDays(-1) && local.Hour >= settings.StartHour;
            if (!force && (doneToday || !(inWindow || missedADay)))
            {
                return new RetentionTenantResult(tenant.TenantId, tenant.Code, false, deleted, null);
            }

            foreach (var kind in Kinds)
            {
                for (var batch = 0; batch < settings.MaxBatchesPerKind; batch++)
                {
                    var count = await repository.PurgeBatchAsync(tenant.TenantId, kind, runDate, settings.BatchSize, cancellationToken).ConfigureAwait(false);
                    deleted[kind] += count;
                    if (count < settings.BatchSize)
                    {
                        break;
                    }
                }
            }

            await repository.FinishAsync(tenant.TenantId, runDate, true, null, cancellationToken).ConfigureAwait(false);
            LogFinished(tenant.Code, deleted.Values.Sum());
            return new RetentionTenantResult(tenant.TenantId, tenant.Code, true, deleted, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFailed(ex, tenant.Code);
            if (runDate != default)
            {
                try
                {
                    await repository.FinishAsync(tenant.TenantId, runDate, false, ex.Message, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception inner) when (inner is not OperationCanceledException)
                {
                    LogFailed(inner, tenant.Code);
                }
            }

            return new RetentionTenantResult(tenant.TenantId, tenant.Code, true, deleted, ex.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Log retention clean-up finished for tenant {TenantCode}: {Rows} rows removed")]
    private partial void LogFinished(string tenantCode, long rows);

    [LoggerMessage(Level = LogLevel.Error, Message = "Log retention clean-up failed for tenant {TenantCode}")]
    private partial void LogFailed(Exception exception, string tenantCode);
}
