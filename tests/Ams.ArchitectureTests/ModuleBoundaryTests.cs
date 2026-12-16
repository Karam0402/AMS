using System.Reflection;
using System.Text.RegularExpressions;

namespace Ams.ArchitectureTests;

/// <summary>
/// Enforces the modular monolith rules from the architecture document. These tests fail the build when a module
/// reaches into another module's internals or a layer takes a dependency it must not have.
/// </summary>
public partial class ModuleBoundaryTests
{
    private static readonly string[] Layers = ["Api", "Application", "Domain", "Infrastructure", "Contracts"];

    private static readonly IReadOnlyList<Assembly> AmsAssemblies = Directory
        .GetFiles(AppContext.BaseDirectory, "Ams.*.dll")
        .Where(f => !Path.GetFileName(f).Contains("Tests", StringComparison.Ordinal))
        .Select(f => Assembly.LoadFrom(f))
        .ToList();

    private static IEnumerable<(string Module, string Layer, Assembly Assembly)> ModuleAssemblies() =>
        AmsAssemblies
            .Select(a => (Parts: a.GetName().Name!.Split('.'), Assembly: a))
            .Where(x => x.Parts.Length == 3 && Layers.Contains(x.Parts[2]) && x.Parts[1] != "Infrastructure")
            .Select(x => (x.Parts[1], x.Parts[2], x.Assembly));

    private static IEnumerable<string> References(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(r => r.Name!);

    [Theory]
    [InlineData("Platform")]
    [InlineData("Configuration")]
    [InlineData("Asset")]
    [InlineData("Maintenance")]
    [InlineData("Audit")]
    [InlineData("Reporting")]
    public void Module_assemblies_are_discovered(string module) =>
        Assert.Contains(ModuleAssemblies(), m => m.Module == module && m.Layer == "Domain");

    [Fact]
    public void Modules_only_use_other_modules_through_their_Contracts()
    {
        var modules = ModuleAssemblies().Select(m => m.Module).ToHashSet();
        var violations =
            from m in ModuleAssemblies()
            from reference in References(m.Assembly)
            let parts = reference.Split('.')
            where parts.Length == 3 && parts[0] == "Ams" && modules.Contains(parts[1]) && parts[1] != m.Module && parts[2] != "Contracts"
            select $"{m.Assembly.GetName().Name} -> {reference}";

        Assert.Empty(violations);
    }

    [Fact]
    public void Domain_depends_only_on_the_shared_kernel()
    {
        var violations =
            from m in ModuleAssemblies().Where(m => m.Layer == "Domain")
            from reference in References(m.Assembly)
            where reference.StartsWith("Ams.", StringComparison.Ordinal) && reference != "Ams.SharedKernel"
               || reference.StartsWith("Dapper", StringComparison.Ordinal)
               || reference.StartsWith("Microsoft.Data.SqlClient", StringComparison.Ordinal)
               || reference.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal)
            select $"{m.Assembly.GetName().Name} -> {reference}";

        Assert.Empty(violations);
    }

    [Fact]
    public void Application_layer_does_not_touch_the_database_or_web_directly()
    {
        var violations =
            from m in ModuleAssemblies().Where(m => m.Layer == "Application")
            from reference in References(m.Assembly)
            where reference.StartsWith("Ams.Infrastructure", StringComparison.Ordinal)
               || reference.EndsWith(".Infrastructure", StringComparison.Ordinal)
               || reference.EndsWith(".Api", StringComparison.Ordinal)
               || reference.StartsWith("Dapper", StringComparison.Ordinal)
               || reference.StartsWith("Microsoft.Data.SqlClient", StringComparison.Ordinal)
            select $"{m.Assembly.GetName().Name} -> {reference}";

        Assert.Empty(violations);
    }

    [Fact]
    public void Contracts_depend_on_nothing_but_the_shared_kernel()
    {
        var violations =
            from m in ModuleAssemblies().Where(m => m.Layer == "Contracts")
            from reference in References(m.Assembly)
            where reference.StartsWith("Ams.", StringComparison.Ordinal) && reference != "Ams.SharedKernel"
            select $"{m.Assembly.GetName().Name} -> {reference}";

        Assert.Empty(violations);
    }

    [Fact]
    public void Building_blocks_never_depend_on_modules()
    {
        var modules = ModuleAssemblies().Select(m => m.Assembly.GetName().Name).ToHashSet();
        var violations =
            from a in AmsAssemblies
            let name = a.GetName().Name!
            where name == "Ams.SharedKernel" || name.StartsWith("Ams.Infrastructure.", StringComparison.Ordinal)
            from reference in References(a)
            where modules.Contains(reference)
            select $"{name} -> {reference}";

        Assert.Empty(violations);
    }

    /// <summary>Every stored procedure the code calls must exist as a script in /database/Procedures.</summary>
    [Fact]
    public void Every_called_stored_procedure_has_a_script_in_source_control()
    {
        var root = FindRepositoryRoot();
        var calls = Directory.GetFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .SelectMany(f => SpCallPattern().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value))
            .Distinct()
            .ToList();
        Assert.NotEmpty(calls);

        var missing = calls
            .Where(name => !File.Exists(Path.Combine(root, "database", "Procedures", name.Split('.')[0], name.Split('.')[1] + ".sql")))
            .ToList();

        Assert.Empty(missing);
    }

    /// <summary>Application code must not embed SQL statements; data access goes through stored procedures.</summary>
    [Fact]
    public void Module_code_contains_no_inline_sql()
    {
        var root = FindRepositoryRoot();
        var offenders = Directory.GetFiles(Path.Combine(root, "src", "Modules"), "*.cs", SearchOption.AllDirectories)
            .Where(f => InlineSqlPattern().IsMatch(File.ReadAllText(f)))
            .Select(f => Path.GetRelativePath(root, f))
            .ToList();

        Assert.Empty(offenders);
    }

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AMS.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root (AMS.slnx) not found.");
    }

    [GeneratedRegex(@"new SpCommand\(""([A-Za-z0-9_]+\.[A-Za-z0-9_]+)""")]
    private static partial Regex SpCallPattern();

    [GeneratedRegex(@"""\s*(SELECT\s+.+\s+FROM|INSERT\s+INTO|UPDATE\s+\w+\s+SET|DELETE\s+FROM)\b", RegexOptions.IgnoreCase)]
    private static partial Regex InlineSqlPattern();
}
