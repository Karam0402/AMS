using System.Reflection;
using DbUp;
using DbUp.Engine;
using DbUp.Helpers;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;

namespace Ams.DbMigrator;

/// <summary>
/// Applies AMS database scripts. Migrations (tables, types, policies) run once and are journalled in dbo.SchemaVersions;
/// stored procedures are CREATE OR ALTER scripts that run on every deployment so the database always matches source control.
/// </summary>
public sealed class AmsDatabaseMigrator(string ownerConnectionString, TextWriter output)
{
    private static readonly Assembly ScriptAssembly = typeof(AmsDatabaseMigrator).Assembly;
    private static readonly TimeSpan MigrationTimeout = TimeSpan.FromMinutes(30);

    public void EnsureDatabase() => DbUp.EnsureDatabase.For.SqlDatabase(ownerConnectionString);

    public void Migrate()
    {
        Run(DeployChanges.To
            .SqlDatabase(ownerConnectionString)
            .WithScriptsEmbeddedInAssembly(ScriptAssembly, name => name.Contains(".database.Migrations.", StringComparison.Ordinal))
            .WithTransactionPerScript()
            .WithExecutionTimeout(MigrationTimeout) // index builds on large masters run well past 30 s
            .JournalToSqlTable("dbo", "SchemaVersions")
            .LogScriptOutput()
            .LogTo(new TextLog(output))
            .Build(), "migrations");

        Run(DeployChanges.To
            .SqlDatabase(ownerConnectionString)
            .WithScriptsEmbeddedInAssembly(ScriptAssembly, name => name.Contains(".database.Procedures.", StringComparison.Ordinal))
            .WithTransactionPerScript()
            .JournalTo(new NullJournal())
            .LogTo(new TextLog(output))
            .Build(), "stored procedures");
    }

    /// <summary>
    /// Creates (or updates the password of) a SQL login for the API and adds its database user to AmsAppRole.
    /// The API must use this login: it can only execute procedures and is fully subject to Row-Level Security.
    /// </summary>
    public void CreateAppLogin(string loginName, string password)
    {
        ValidateIdentifier(loginName);
        var database = new SqlConnectionStringBuilder(ownerConnectionString).InitialCatalog;
        using var connection = new SqlConnection(ownerConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();

        // Identifiers cannot be parameters; the name is validated above and quoted with QUOTENAME.
        command.CommandText = $"""
            DECLARE @sql NVARCHAR(MAX);
            IF SUSER_ID(@Login) IS NULL
                SET @sql = N'CREATE LOGIN ' + QUOTENAME(@Login) + N' WITH PASSWORD = ' + QUOTENAME(@Password, '''') + N', CHECK_POLICY = ON, DEFAULT_DATABASE = ' + QUOTENAME(@Db) + N';';
            ELSE
                SET @sql = N'ALTER LOGIN ' + QUOTENAME(@Login) + N' WITH PASSWORD = ' + QUOTENAME(@Password, '''') + N';';
            EXEC master.sys.sp_executesql @sql;
            IF DATABASE_PRINCIPAL_ID(@Login) IS NULL
            BEGIN
                SET @sql = N'CREATE USER ' + QUOTENAME(@Login) + N' FOR LOGIN ' + QUOTENAME(@Login) + N';';
                EXEC sys.sp_executesql @sql;
            END;
            IF IS_ROLEMEMBER(N'AmsAppRole', @Login) = 0
            BEGIN
                SET @sql = N'ALTER ROLE AmsAppRole ADD MEMBER ' + QUOTENAME(@Login) + N';';
                EXEC sys.sp_executesql @sql;
            END;
            """;
        command.Parameters.AddWithValue("@Login", loginName);
        command.Parameters.AddWithValue("@Password", password);
        command.Parameters.AddWithValue("@Db", database);
        command.ExecuteNonQuery();
        output.WriteLine($"App login '{loginName}' is ready and in AmsAppRole.");
    }

    /// <summary>Creates a tenant with an Administrator role and user (idempotent; re-running resets the admin password).</summary>
    public (int TenantId, long UserId) SeedTenant(string tenantCode, string tenantName, string adminUserName, string adminPassword, string? adminEmail)
    {
        var hash = new PasswordHasher<object>().HashPassword(new object(), adminPassword);
        using var connection = new SqlConnection(ownerConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "Admin.usp_Bootstrap_Tenant";
        command.CommandType = System.Data.CommandType.StoredProcedure;
        command.Parameters.AddWithValue("@TenantCode", tenantCode);
        command.Parameters.AddWithValue("@TenantName", tenantName);
        command.Parameters.AddWithValue("@AdminUserName", adminUserName);
        command.Parameters.AddWithValue("@AdminDisplayName", "Administrator");
        command.Parameters.AddWithValue("@AdminEmail", (object?)adminEmail ?? DBNull.Value);
        command.Parameters.AddWithValue("@AdminPasswordHash", hash);
        using var reader = command.ExecuteReader();
        reader.Read();
        var result = (reader.GetInt32(0), reader.GetInt64(1));
        output.WriteLine($"Tenant '{tenantCode}' ready (TenantId {result.Item1}); administrator '{adminUserName}' (UserId {result.Item2}).");
        return result;
    }

    private static void Run(UpgradeEngine engine, string label)
    {
        var result = engine.PerformUpgrade();
        if (!result.Successful)
        {
            throw new InvalidOperationException($"Database {label} failed on script '{result.ErrorScript?.Name}'.", result.Error);
        }
    }

    private static void ValidateIdentifier(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 128 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
        {
            throw new ArgumentException("Login names may contain letters, digits, '_' and '-' only.", nameof(name));
        }
    }

    private sealed class TextLog(TextWriter writer) : DbUp.Engine.Output.IUpgradeLog
    {
        public void LogTrace(string format, params object[] args) { }

        public void LogDebug(string format, params object[] args) { }

        public void LogInformation(string format, params object[] args) => writer.WriteLine(Format(format, args));

        public void LogWarning(string format, params object[] args) => writer.WriteLine("WARN  " + Format(format, args));

        public void LogError(string format, params object[] args) => writer.WriteLine("ERROR " + Format(format, args));

        public void LogError(Exception ex, string format, params object[] args) => writer.WriteLine("ERROR " + Format(format, args) + Environment.NewLine + ex.Message);

        private static string Format(string format, object[] args) =>
            args.Length == 0 ? format : string.Format(System.Globalization.CultureInfo.InvariantCulture, format, args);
    }
}
