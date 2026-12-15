using System.Data;
using System.Threading.Channels;
using Ams.Infrastructure.Data.Sql;
using Ams.SharedKernel.Logging;
using Dapper;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ams.Infrastructure.Logging;

/// <summary>
/// Drains the execution log queue and bulk-inserts into Logging.ApiExecutionLog and Logging.DbExecutionLog
/// through table-valued parameters. Failures are written to Serilog and never reach the user.
/// </summary>
public sealed partial class ExecutionLogWriter(
    ExecutionLogQueue queue,
    ISqlConnectionFactory connectionFactory,
    IOptions<LoggingOptions> options,
    ILogger<ExecutionLogWriter> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMilliseconds(options.Value.FlushIntervalMilliseconds);
        using var timer = new PeriodicTimer(interval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                await FlushAsync(stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }

        // Final flush so nothing queued is lost on a graceful shutdown.
        await FlushAsync(CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Writes everything currently queued. Public for tests.</summary>
    public async Task FlushAsync(CancellationToken cancellationToken)
    {
        var batchSize = options.Value.BatchSize;
        List<ApiExecutionLogEntry> api;
        while ((api = Drain(queue.ApiEntries.Reader, batchSize)).Count > 0)
        {
            await WriteAsync("Logging.usp_ApiExecutionLog_InsertBatch", ToTable(api), "Logging.ApiExecutionLogType", api.Count, cancellationToken).ConfigureAwait(false);
        }

        List<DbExecutionLogEntry> db;
        while ((db = Drain(queue.DbEntries.Reader, batchSize)).Count > 0)
        {
            await WriteAsync("Logging.usp_DbExecutionLog_InsertBatch", ToTable(db), "Logging.DbExecutionLogType", db.Count, cancellationToken).ConfigureAwait(false);
        }
    }

    private static List<T> Drain<T>(ChannelReader<T> reader, int max)
    {
        var items = new List<T>();
        while (items.Count < max && reader.TryRead(out var item))
        {
            items.Add(item);
        }

        return items;
    }

    private async Task WriteAsync(string procedure, DataTable rows, string typeName, int count, CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = await connectionFactory.OpenSystemConnectionAsync(cancellationToken).ConfigureAwait(false);
            await connection.ExecuteAsync(new CommandDefinition(
                procedure,
                new { Rows = rows.AsTableValuedParameter(typeName) },
                commandType: CommandType.StoredProcedure,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Logging must never crash the host.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogWriteFailed(logger, ex, count, procedure);
        }
        finally
        {
            rows.Dispose();
        }
    }

    internal static DataTable ToTable(IEnumerable<ApiExecutionLogEntry> entries)
    {
        var table = new DataTable();
        table.Locale = System.Globalization.CultureInfo.InvariantCulture;
        table.Columns.Add("TenantId", typeof(int));
        table.Columns.Add("UserId", typeof(long));
        table.Columns.Add("CorrelationId", typeof(string));
        table.Columns.Add("ApiName", typeof(string));
        table.Columns.Add("ApiIdentifier", typeof(string));
        table.Columns.Add("ApiConfigVersion", typeof(int));
        table.Columns.Add("Module", typeof(string));
        table.Columns.Add("HttpMethod", typeof(string));
        table.Columns.Add("Path", typeof(string));
        table.Columns.Add("QueryString", typeof(string));
        table.Columns.Add("RequestAt", typeof(DateTime));
        table.Columns.Add("ResponseAt", typeof(DateTime));
        table.Columns.Add("DurationMs", typeof(int));
        table.Columns.Add("StatusCode", typeof(short));
        table.Columns.Add("IsSuccess", typeof(bool));
        table.Columns.Add("RequestPayload", typeof(string));
        table.Columns.Add("ErrorCode", typeof(string));
        table.Columns.Add("ErrorMessage", typeof(string));
        table.Columns.Add("ExceptionDetail", typeof(string));
        table.Columns.Add("ClientIp", typeof(string));
        table.Columns.Add("UserAgent", typeof(string));
        foreach (var e in entries)
        {
            table.Rows.Add(
                (object?)e.TenantId ?? DBNull.Value, (object?)e.UserId ?? DBNull.Value, e.CorrelationId, Cut(e.ApiName, 200),
                Cut(e.ApiIdentifier, 200), (object?)e.ApiConfigVersion ?? DBNull.Value, Cut(e.Module, 50), e.HttpMethod, Cut(e.Path, 400),
                Cut(e.QueryString, 2000), e.RequestAt, e.ResponseAt, e.DurationMs, (short)e.StatusCode, e.IsSuccess,
                (object?)e.RequestPayload ?? DBNull.Value, Cut(e.ErrorCode, 100), Cut(e.ErrorMessage, 2000),
                (object?)e.ExceptionDetail ?? DBNull.Value, Cut(e.ClientIp, 64), Cut(e.UserAgent, 400));
        }

        return table;
    }

    internal static DataTable ToTable(IEnumerable<DbExecutionLogEntry> entries)
    {
        var table = new DataTable();
        table.Locale = System.Globalization.CultureInfo.InvariantCulture;
        table.Columns.Add("TenantId", typeof(int));
        table.Columns.Add("UserId", typeof(long));
        table.Columns.Add("CorrelationId", typeof(string));
        table.Columns.Add("ProcedureName", typeof(string));
        table.Columns.Add("OperationId", typeof(Guid));
        table.Columns.Add("ApiIdentifier", typeof(string));
        table.Columns.Add("Module", typeof(string));
        table.Columns.Add("StartedAt", typeof(DateTime));
        table.Columns.Add("EndedAt", typeof(DateTime));
        table.Columns.Add("DurationMs", typeof(int));
        table.Columns.Add("RowsAffected", typeof(int));
        table.Columns.Add("IsSuccess", typeof(bool));
        table.Columns.Add("SqlErrorNumber", typeof(int));
        table.Columns.Add("ErrorMessage", typeof(string));
        foreach (var e in entries)
        {
            table.Rows.Add(
                (object?)e.TenantId ?? DBNull.Value, (object?)e.UserId ?? DBNull.Value, e.CorrelationId, Cut(e.ProcedureName, 256),
                e.OperationId, Cut(e.ApiIdentifier, 200), Cut(e.Module, 50), e.StartedAt, e.EndedAt, e.DurationMs,
                (object?)e.RowsAffected ?? DBNull.Value, e.IsSuccess, (object?)e.SqlErrorNumber ?? DBNull.Value, Cut(e.ErrorMessage, 2000));
        }

        return table;
    }

    private static object Cut(string? value, int max) =>
        value is null ? DBNull.Value : value.Length <= max ? value : value[..max];

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to write {Count} execution log entries with {Procedure}")]
    private static partial void LogWriteFailed(ILogger logger, Exception exception, int count, string procedure);
}
