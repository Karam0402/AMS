namespace Ams.Infrastructure.Data;

public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    /// <summary>Connection string for the application login (member of AmsAppRole, EXECUTE only).</summary>
    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>Default command timeout for stored procedures, in seconds.</summary>
    public int CommandTimeoutSeconds { get; set; } = 30;
}
