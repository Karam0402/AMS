namespace Ams.Infrastructure.Logging;

public sealed class LoggingOptions
{
    public const string SectionName = "AmsLogging";

    /// <summary>Write API and DB execution logs to SQL Server. Turn off only for local troubleshooting.</summary>
    public bool WriteExecutionLogsToDatabase { get; set; } = true;

    /// <summary>Maximum entries waiting in memory. When full, entries go to the Serilog sinks instead.</summary>
    public int QueueCapacity { get; set; } = 10_000;

    public int BatchSize { get; set; } = 200;

    public int FlushIntervalMilliseconds { get; set; } = 2_000;

    /// <summary>Request bodies longer than this are truncated before logging.</summary>
    public int MaxPayloadLength { get; set; } = 8_192;

    /// <summary>Extra JSON property names to mask, on top of the built-in list.</summary>
    public IList<string> AdditionalSensitiveFields { get; } = [];
}
