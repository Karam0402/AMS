using Ams.Platform.Application.Abstractions;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Results;

namespace Ams.Platform.Application.Logs;

public enum LogKind
{
    Api,
    Database,
    Security,
    Audit,
}

public interface ILogQueries
{
    /// <summary>Everything recorded for one user action, across API, database, audit, security and client logs.</summary>
    Task<Result<RequestTrace>> GetTraceAsync(string correlationId, CancellationToken cancellationToken);

    Task<Result<LogPage<ApiLogRow>>> ListApiLogsAsync(ApiLogFilter filter, LogWindow window, CancellationToken cancellationToken);

    Task<Result<LogPage<DbLogRow>>> ListDbLogsAsync(DbLogFilter filter, LogWindow window, CancellationToken cancellationToken);

    Task<Result<LogPage<SecurityEventRow>>> ListSecurityEventsAsync(SecurityEventFilter filter, LogWindow window, CancellationToken cancellationToken);

    Task<Result<LogPage<AuditRow>>> ListAuditAsync(AuditFilter filter, LogWindow window, CancellationToken cancellationToken);

    /// <summary>The change history of one record, for the History tab of an edit screen.</summary>
    Task<Result<LogPage<AuditRow>>> EntityHistoryAsync(string module, string entityType, string entityId, long? before, int? pageSize, CancellationToken cancellationToken);

    Task<Result<RetentionStatus>> GetRetentionStatusAsync(CancellationToken cancellationToken);

    /// <summary>Checks an export request. Nothing is written until <see cref="WriteExportAsync"/> runs.</summary>
    Result<LogExport> PrepareExport(LogKind kind, object filter, LogWindow window);

    /// <summary>Writes CSV for a prepared export (at most <see cref="LogQueries.MaxExportRows"/> rows) and records the export as a security event.</summary>
    Task<int> WriteExportAsync(LogExport export, TextWriter writer, CancellationToken cancellationToken);
}

/// <summary>A checked export request: what to read and the file name to offer.</summary>
public sealed record LogExport(LogKind Kind, object Filter, DateTime FromUtc, DateTime ToUtc, string FileName);

public sealed class LogQueries(ILogQueryRepository repository, ISecurityEventLogger securityLog, IRequestContext requestContext, TimeProvider clock) : ILogQueries
{
    public const int DefaultPageSize = 100;
    public const int MaxPageSize = 500;
    public const int MaxExportRows = 100_000;
    public const int ExportBatchSize = 5_000;
    public const int MaxRangeDays = 366;

    public async Task<Result<RequestTrace>> GetTraceAsync(string correlationId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(correlationId) || correlationId.Length > 64 || !correlationId.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
        {
            return Error.Validation("INVALID_CORRELATION_ID", "The correlation ID is not valid.", "correlationId");
        }

        return await repository.GetTraceAsync(correlationId, cancellationToken).ConfigureAwait(false);
    }

    public Task<Result<LogPage<ApiLogRow>>> ListApiLogsAsync(ApiLogFilter filter, LogWindow window, CancellationToken cancellationToken)
    {
        var clean = Clean(filter);
        return PageAsync(window, (from, to, before, size) => repository.ListApiLogsAsync(clean, from, to, before, size, cancellationToken));
    }

    public Task<Result<LogPage<DbLogRow>>> ListDbLogsAsync(DbLogFilter filter, LogWindow window, CancellationToken cancellationToken)
    {
        var clean = Clean(filter);
        return PageAsync(window, (from, to, before, size) => repository.ListDbLogsAsync(clean, from, to, before, size, cancellationToken));
    }

    public Task<Result<LogPage<SecurityEventRow>>> ListSecurityEventsAsync(SecurityEventFilter filter, LogWindow window, CancellationToken cancellationToken)
    {
        var clean = Clean(filter);
        return PageAsync(window, (from, to, before, size) => repository.ListSecurityEventsAsync(clean, from, to, before, size, cancellationToken));
    }

    public Task<Result<LogPage<AuditRow>>> ListAuditAsync(AuditFilter filter, LogWindow window, CancellationToken cancellationToken)
    {
        var clean = Clean(filter);
        return PageAsync(window, (from, to, before, size) => repository.ListAuditAsync(clean, from, to, before, size, cancellationToken));
    }

    public async Task<Result<LogPage<AuditRow>>> EntityHistoryAsync(string module, string entityType, string entityId, long? before, int? pageSize, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(module) || module.Length > 50
            || string.IsNullOrWhiteSpace(entityType) || entityType.Length > 100
            || string.IsNullOrWhiteSpace(entityId) || entityId.Length > 64)
        {
            return Error.Validation("INVALID_ENTITY", "Module, record type and record id are required.", "entityId");
        }

        var size = pageSize ?? 50;
        if (size is < 1 or > MaxPageSize)
        {
            return Error.Validation("INVALID_PAGE_SIZE", $"Page size must be between 1 and {MaxPageSize}.", "pageSize");
        }

        var rows = await repository.EntityHistoryAsync(module.Trim(), entityType.Trim(), entityId.Trim(), before, size, cancellationToken).ConfigureAwait(false);
        var (items, next) = Trim(rows, size);
        return new LogPage<AuditRow>(items, next, DateTime.MinValue, DateTime.MinValue);
    }

    public async Task<Result<RetentionStatus>> GetRetentionStatusAsync(CancellationToken cancellationToken) =>
        await repository.GetRetentionStatusAsync(cancellationToken).ConfigureAwait(false);

    public Result<LogExport> PrepareExport(LogKind kind, object filter, LogWindow window)
    {
        var range = ResolveRange(window);
        if (range.IsFailure)
        {
            return Result<LogExport>.Failure(range.Errors);
        }

        object clean = filter switch
        {
            ApiLogFilter f when kind == LogKind.Api => Clean(f),
            DbLogFilter f when kind == LogKind.Database => Clean(f),
            SecurityEventFilter f when kind == LogKind.Security => Clean(f),
            AuditFilter f when kind == LogKind.Audit => Clean(f),
            _ => throw new ArgumentException("The filter does not match the log kind.", nameof(filter)),
        };

        var (from, to) = range.Value;
        var name = $"{kind.ToString().ToLowerInvariant()}-log-{from:yyyyMMdd}-{to:yyyyMMdd}.csv";
        return new LogExport(kind, clean, from, to, name);
    }

    public async Task<int> WriteExportAsync(LogExport export, TextWriter writer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(export);
        ArgumentNullException.ThrowIfNull(writer);
        var rows = export.Kind switch
        {
            LogKind.Api => await WriteAsync(writer, LogCsv.Api, (before, size) => repository.ListApiLogsAsync((ApiLogFilter)export.Filter, export.FromUtc, export.ToUtc, before, size, cancellationToken), cancellationToken).ConfigureAwait(false),
            LogKind.Database => await WriteAsync(writer, LogCsv.Database, (before, size) => repository.ListDbLogsAsync((DbLogFilter)export.Filter, export.FromUtc, export.ToUtc, before, size, cancellationToken), cancellationToken).ConfigureAwait(false),
            LogKind.Security => await WriteAsync(writer, LogCsv.Security, (before, size) => repository.ListSecurityEventsAsync((SecurityEventFilter)export.Filter, export.FromUtc, export.ToUtc, before, size, cancellationToken), cancellationToken).ConfigureAwait(false),
            _ => await WriteAsync(writer, LogCsv.Audit, (before, size) => repository.ListAuditAsync((AuditFilter)export.Filter, export.FromUtc, export.ToUtc, before, size, cancellationToken), cancellationToken).ConfigureAwait(false),
        };

        await securityLog.LogAsync(
            new SecurityEvent(
                SecurityEventTypes.LogsExported,
                true,
                requestContext.TenantId,
                requestContext.UserId,
                requestContext.UserName,
                $"{export.Kind} log, {export.FromUtc:yyyy-MM-dd HH:mm} to {export.ToUtc:yyyy-MM-dd HH:mm} UTC, {rows} rows"),
            CancellationToken.None).ConfigureAwait(false);
        return rows;
    }

    private static async Task<int> WriteAsync<T>(TextWriter writer, LogCsv.Columns<T> columns, Func<long?, int, Task<IReadOnlyList<T>>> fetch, CancellationToken cancellationToken)
        where T : IKeysetRow
    {
        await writer.WriteLineAsync(columns.Header.AsMemory(), cancellationToken).ConfigureAwait(false);
        var written = 0;
        long? before = null;
        while (written < MaxExportRows)
        {
            var size = Math.Min(ExportBatchSize, MaxExportRows - written);
            var rows = await fetch(before, size).ConfigureAwait(false);
            var (items, next) = Trim(rows, size);
            foreach (var row in items)
            {
                await writer.WriteLineAsync(columns.Line(row).AsMemory(), cancellationToken).ConfigureAwait(false);
            }

            written += items.Count;
            if (next is null)
            {
                break;
            }

            before = next;
        }

        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        return written;
    }

    private async Task<Result<LogPage<T>>> PageAsync<T>(LogWindow window, Func<DateTime, DateTime, long?, int, Task<IReadOnlyList<T>>> fetch)
        where T : IKeysetRow
    {
        var range = ResolveRange(window);
        if (range.IsFailure)
        {
            return Result<LogPage<T>>.Failure(range.Errors);
        }

        var size = window.PageSize ?? DefaultPageSize;
        if (size is < 1 or > MaxPageSize)
        {
            return Error.Validation("INVALID_PAGE_SIZE", $"Page size must be between 1 and {MaxPageSize}.", "pageSize");
        }

        var (from, to) = range.Value;
        var rows = await fetch(from, to, window.Before, size).ConfigureAwait(false);
        var (items, next) = Trim(rows, size);
        return new LogPage<T>(items, next, from, to);
    }

    /// <summary>The procedures return one row more than asked; it only says that another page exists.</summary>
    private static (IReadOnlyList<T> Items, long? Next) Trim<T>(IReadOnlyList<T> rows, int size)
        where T : IKeysetRow
    {
        if (rows.Count <= size)
        {
            return (rows, null);
        }

        var items = rows.Take(size).ToList();
        return (items, items[^1].Id);
    }

    internal Result<(DateTime From, DateTime To)> ResolveRange(LogWindow window)
    {
        var to = ToUtc(window.ToUtc) ?? clock.GetUtcNow().UtcDateTime;
        var from = ToUtc(window.FromUtc) ?? to.AddHours(-24);
        if (from >= to)
        {
            return Error.Validation("INVALID_DATE_RANGE", "Choose a start date before the end date.", "from");
        }

        if ((to - from).TotalDays > MaxRangeDays)
        {
            return Error.Validation("DATE_RANGE_TOO_LONG", $"Choose a range of at most {MaxRangeDays} days.", "from");
        }

        return (from, to);
    }

    private static DateTime? ToUtc(DateTime? value) => value switch
    {
        null => null,
        { Kind: DateTimeKind.Local } v => v.ToUniversalTime(),
        { Kind: DateTimeKind.Unspecified } v => DateTime.SpecifyKind(v, DateTimeKind.Utc),
        var v => v,
    };

    private static string? Text(string? value, int max)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed.Length > max ? trimmed[..max] : trimmed;
    }

    private static ApiLogFilter Clean(ApiLogFilter f) => f with { UserName = Text(f.UserName, 100), Endpoint = Text(f.Endpoint, 200) };

    private static DbLogFilter Clean(DbLogFilter f) => f with { ProcedureName = Text(f.ProcedureName, 256) };

    private static SecurityEventFilter Clean(SecurityEventFilter f) => f with { UserName = Text(f.UserName, 100), EventType = Text(f.EventType, 50) };

    private static AuditFilter Clean(AuditFilter f) => f with
    {
        UserName = Text(f.UserName, 100),
        Module = Text(f.Module, 50),
        EntityType = Text(f.EntityType, 100),
        EntityId = Text(f.EntityId, 64),
        Action = Text(f.Action, 20),
        Search = Text(f.Search, 100),
    };
}
