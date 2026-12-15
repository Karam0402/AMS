using Microsoft.Extensions.Configuration;

namespace Ams.DbMigrator;

// Usage (from the repository root):
//   dotnet run --project src/Host/Ams.DbMigrator -- [--ensure-database] [--create-app-login] [--seed-tenant]
// Settings come from appsettings.json, environment variables (AMS_ prefix) or the command line, e.g.
//   --ConnectionStrings:Owner "Server=...;Database=AMS;..." --AppLogin:Password "..." --Seed:AdminPassword "..."
internal static class MigratorProgram
{
    public static int Main(string[] args)
    {
        var flags = args.Where(a => a.StartsWith("--", StringComparison.Ordinal) && !a.Contains(':', StringComparison.Ordinal) && !a.Contains('=', StringComparison.Ordinal))
            .Select(a => a.ToUpperInvariant()).ToHashSet();
        var settingArgs = args.Where(a => !flags.Contains(a.ToUpperInvariant())).ToArray();

        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true)
            .AddEnvironmentVariables("AMS_")
            .AddCommandLine(settingArgs)
            .Build();

        var connectionString = configuration.GetConnectionString("Owner");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Console.Error.WriteLine("ConnectionStrings:Owner is required (a login that owns the AMS database).");
            return 1;
        }

        try
        {
            var migrator = new AmsDatabaseMigrator(connectionString, Console.Out);
            if (flags.Contains("--ENSURE-DATABASE"))
            {
                migrator.EnsureDatabase();
            }

            migrator.Migrate();

            if (flags.Contains("--CREATE-APP-LOGIN"))
            {
                var password = configuration["AppLogin:Password"];
                if (string.IsNullOrWhiteSpace(password))
                {
                    Console.Error.WriteLine("AppLogin:Password is required with --create-app-login.");
                    return 1;
                }

                migrator.CreateAppLogin(configuration["AppLogin:Name"] ?? "ams_app", password);
            }

            if (flags.Contains("--SEED-TENANT"))
            {
                var password = configuration["Seed:AdminPassword"];
                if (string.IsNullOrWhiteSpace(password) || password.Length < 10)
                {
                    Console.Error.WriteLine("Seed:AdminPassword (at least 10 characters) is required with --seed-tenant.");
                    return 1;
                }

                migrator.SeedTenant(
                    configuration["Seed:TenantCode"] ?? "DEMO",
                    configuration["Seed:TenantName"] ?? "Demo Company",
                    configuration["Seed:AdminUserName"] ?? "admin",
                    password,
                    configuration["Seed:AdminEmail"]);
            }

            Console.WriteLine("Database is up to date.");
            return 0;
        }
        catch (Exception ex) when (ex is InvalidOperationException or Microsoft.Data.SqlClient.SqlException or ArgumentException)
        {
            Console.Error.WriteLine(ex.Message);
            if (ex.InnerException is not null)
            {
                Console.Error.WriteLine(ex.InnerException.Message);
            }

            return 1;
        }
    }
}
