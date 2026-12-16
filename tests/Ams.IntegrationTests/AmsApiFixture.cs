using Ams.DbMigrator;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

namespace Ams.IntegrationTests;

/// <summary>
/// Starts SQL Server 2022 in Docker (or uses AMS_TEST_SQL_OWNER), applies every migration and procedure,
/// creates the low-privilege app login, seeds two tenants, and hosts the API in memory against it.
/// The API connects as the app login, exactly as in production, so Row-Level Security is really exercised.
/// </summary>
public sealed class AmsApiFixture : IAsyncLifetime
{
    public const string AdminPassword = "Admin_Passw0rd!";
    public const string AppLoginPassword = "Str0ng_Api_Key#2026";
    public const string ReaderPassword = "Reader_Passw0rd!";

    private MsSqlContainer? _container;

    public WebApplicationFactory<Program> Factory { get; private set; } = null!;

    public string OwnerConnectionString { get; private set; } = string.Empty;

    public string AppConnectionString { get; private set; } = string.Empty;

    public (int TenantId, long UserId) Demo { get; private set; }

    public (int TenantId, long UserId) Acme { get; private set; }

    public (int TenantId, long UserId) LockTest { get; private set; }

    /// <summary>A tenant used only by the user and role administration tests.</summary>
    public (int TenantId, long UserId) People { get; private set; }

    /// <summary>The platform operator organisation.</summary>
    public (int TenantId, long UserId) SystemTenant { get; private set; }

    /// <summary>A tenant used only by the organisation master tests.</summary>
    public (int TenantId, long UserId) Orgs { get; private set; }

    /// <summary>Phase 3 step 3: logs, audit and retention.</summary>
    public (int TenantId, long UserId) Logs { get; private set; }

    /// <summary>Phase 4: the asset register.</summary>
    public (int TenantId, long UserId) Assets { get; private set; }

    /// <summary>Phase 5: maintenance and tickets.</summary>
    public (int TenantId, long UserId) Maint { get; private set; }

    /// <summary>Phase 6: asset audit.</summary>
    public (int TenantId, long UserId) AuditTenant { get; private set; }

    /// <summary>Phase 7: reporting.</summary>
    public (int TenantId, long UserId) Reports { get; private set; }

    public long DemoReaderUserId { get; private set; }

    /// <summary>Attachments written by the tests; removed at the end.</summary>
    public string DocumentRoot { get; } = Path.Combine(Path.GetTempPath(), "ams-it-docs-" + Guid.NewGuid().ToString("N")[..8]);

    public async Task InitializeAsync()
    {
        var server = Environment.GetEnvironmentVariable("AMS_TEST_SQL_OWNER");
        if (string.IsNullOrEmpty(server))
        {
            _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();
            await _container.StartAsync();
            server = _container.GetConnectionString();
        }

        var owner = new SqlConnectionStringBuilder(server) { InitialCatalog = "AMS_IT_" + Guid.NewGuid().ToString("N")[..8], TrustServerCertificate = true };
        OwnerConnectionString = owner.ConnectionString;

        var migrator = new AmsDatabaseMigrator(OwnerConnectionString, TextWriter.Null);
        migrator.EnsureDatabase();
        migrator.Migrate();
        var appLogin = "ams_it_" + Guid.NewGuid().ToString("N")[..6];
        migrator.CreateAppLogin(appLogin, AppLoginPassword);
        Demo = migrator.SeedTenant("DEMO", "Demo Company", "admin", AdminPassword, null);
        Acme = migrator.SeedTenant("ACME", "Acme Ltd", "admin", AdminPassword, null);
        LockTest = migrator.SeedTenant("LOCKTEST", "Lockout Test", "admin", AdminPassword, null);
        People = migrator.SeedTenant("PEOPLE", "People Admin Test", "admin", AdminPassword, null);
        SystemTenant = migrator.SeedTenant("SYSTEM", "AMS Platform", "operator", AdminPassword, null);
        Orgs = migrator.SeedTenant("ORGS", "Organisation Test", "admin", AdminPassword, null);
        Logs = migrator.SeedTenant("LOGS", "Logs Test", "admin", AdminPassword, null);
        Assets = migrator.SeedTenant("ASSETS", "Asset Test", "admin", AdminPassword, null);
        Maint = migrator.SeedTenant("MAINT", "Maintenance Test", "admin", AdminPassword, null);
        AuditTenant = migrator.SeedTenant("AUDIT", "Audit Test", "admin", AdminPassword, null);
        Reports = migrator.SeedTenant("REPORTS", "Reporting Test", "admin", AdminPassword, null);
        DemoReaderUserId = await CreateUserWithoutRolesAsync(Demo.TenantId, "reader", ReaderPassword);

        AppConnectionString = new SqlConnectionStringBuilder(OwnerConnectionString)
        {
            UserID = appLogin,
            Password = AppLoginPassword,
            IntegratedSecurity = false,
        }.ConnectionString;

        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Database:ConnectionString", AppConnectionString);
            builder.UseSetting("Jwt:SigningKey", "integration-test-signing-key-0123456789abcdef");
            builder.UseSetting("AmsLogging:FlushIntervalMilliseconds", "60000");
            builder.UseSetting("RateLimiting:LoginPerMinute", "1000");
            builder.UseSetting("Retention:Enabled", "false");
            builder.UseSetting("Documents:RootPath", DocumentRoot);
            builder.UseSetting("MaintenanceJobs:Enabled", "false");
        });
    }

    public async Task DisposeAsync()
    {
        await Factory.DisposeAsync();
        if (Directory.Exists(DocumentRoot))
        {
            Directory.Delete(DocumentRoot, recursive: true);
        }
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    /// <summary>The public id of a user, read as the database owner within the user's tenant.</summary>
    public async Task<Guid> PublicIdAsync((int TenantId, long UserId) user) =>
        (Guid)(await ExecuteAsOwnerAsync(user.TenantId, "SELECT PublicId FROM Security.UserAccount WHERE UserId = " + user.UserId.ToString(System.Globalization.CultureInfo.InvariantCulture) + ";"))!;

    /// <summary>Runs SQL as the database owner within a tenant, for test setup. Returns the first column of the first row.</summary>
    public async Task<object?> ExecuteAsOwnerAsync(int tenantId, string sql)
    {
        await using var connection = new SqlConnection(OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "EXEC sys.sp_set_session_context @key = N'TenantId', @value = @TenantId;\n" + sql;
        command.Parameters.AddWithValue("@TenantId", tenantId);
        return await command.ExecuteScalarAsync();
    }

    /// <summary>Creates a user holding exactly these permissions (through a role of the same name), for permission tests.</summary>
    public async Task<long> CreateUserWithPermissionsAsync(int tenantId, string userName, string password, params string[] permissions)
    {
        var userId = await CreateUserWithoutRolesAsync(tenantId, userName, password);
        var list = string.Join(",", permissions.Select(p => "'" + p.Replace("'", "''", StringComparison.Ordinal) + "'"));
        var id = userId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        await ExecuteAsOwnerAsync(tenantId, $"""
            INSERT INTO Security.Role (TenantId, Code, Name) VALUES (@TenantId, N'R_{userName.ToUpperInvariant()}', N'Role {userName}');
            DECLARE @RoleId INT = SCOPE_IDENTITY();
            INSERT INTO Security.RolePermission (TenantId, RoleId, PermissionId) SELECT @TenantId, @RoleId, PermissionId FROM Security.Permission WHERE Code IN ({list});
            INSERT INTO Security.UserRole (TenantId, UserId, RoleId) VALUES (@TenantId, {id}, @RoleId);
            """);
        return userId;
    }

    private async Task<long> CreateUserWithoutRolesAsync(int tenantId, string userName, string password)
    {
        await using var connection = new SqlConnection(OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            EXEC sys.sp_set_session_context @key = N'TenantId', @value = @TenantId;
            INSERT INTO Security.UserAccount (TenantId, UserName, NormalizedUserName, DisplayName, PasswordHash)
            VALUES (@TenantId, @UserName, UPPER(@UserName), @UserName, @Hash);
            SELECT CAST(SCOPE_IDENTITY() AS BIGINT);
            """;
        command.Parameters.AddWithValue("@TenantId", tenantId);
        command.Parameters.AddWithValue("@UserName", userName);
        command.Parameters.AddWithValue("@Hash", new PasswordHasher<object>().HashPassword(new object(), password));
        return (long)(await command.ExecuteScalarAsync())!;
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<AmsApiFixture>
{
    public const string Name = "AMS API";
}
