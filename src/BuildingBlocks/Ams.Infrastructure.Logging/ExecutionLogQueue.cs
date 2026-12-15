using System.Threading.Channels;
using Ams.SharedKernel.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ams.Infrastructure.Logging;

/// <summary>In-memory queue between request threads and <see cref="ExecutionLogWriter"/>.</summary>
public sealed partial class ExecutionLogQueue : IExecutionLogSink
{
    private readonly ILogger<ExecutionLogQueue> _logger;

    public ExecutionLogQueue(IOptions<LoggingOptions> options, ILogger<ExecutionLogQueue> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _logger = logger;
        var channelOptions = new BoundedChannelOptions(options.Value.QueueCapacity)
        {
            FullMode = BoundedChannelFullMode.DropWrite,
            SingleReader = true,
        };
        ApiEntries = Channel.CreateBounded<ApiExecutionLogEntry>(channelOptions);
        DbEntries = Channel.CreateBounded<DbExecutionLogEntry>(channelOptions);
    }

    internal Channel<ApiExecutionLogEntry> ApiEntries { get; }

    internal Channel<DbExecutionLogEntry> DbEntries { get; }

    public void Write(ApiExecutionLogEntry entry)
    {
        if (!ApiEntries.Writer.TryWrite(entry))
        {
            LogApiOverflow(_logger, entry.CorrelationId, entry.ApiName, entry.StatusCode, entry.DurationMs);
        }
    }

    public void Write(DbExecutionLogEntry entry)
    {
        if (!DbEntries.Writer.TryWrite(entry))
        {
            LogDbOverflow(_logger, entry.CorrelationId, entry.ProcedureName, entry.IsSuccess, entry.DurationMs);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Execution log queue full. API {CorrelationId} {ApiName} {StatusCode} {DurationMs}ms")]
    private static partial void LogApiOverflow(ILogger logger, string correlationId, string apiName, int statusCode, int durationMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Execution log queue full. DB {CorrelationId} {ProcedureName} success={IsSuccess} {DurationMs}ms")]
    private static partial void LogDbOverflow(ILogger logger, string correlationId, string procedureName, bool isSuccess, int durationMs);
}
