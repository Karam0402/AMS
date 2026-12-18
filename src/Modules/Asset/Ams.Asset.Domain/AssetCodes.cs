using System.Text.RegularExpressions;

namespace Ams.Asset.Domain;

/// <summary>Master codes (categories, types, vendors) and asset tags: capital letters, digits and . _ / -.</summary>
public static partial class AssetCodes
{
    // No slash: codes and tags appear in URLs (/asset/assets/{tag}).
    [GeneratedRegex("^[A-Z0-9][A-Z0-9._-]{0,49}$", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();

    [GeneratedRegex("^[A-Z0-9][A-Z0-9._-]{0,59}$", RegexOptions.CultureInvariant)]
    private static partial Regex TagPattern();

    public static readonly IReadOnlyList<string> Classifications = ["Fixed", "IT", "Furniture", "Vehicle", "Machinery", "Consumable", "Other"];


    public static readonly IReadOnlyList<string> DisposalMethods = ["Sold", "Scrapped", "Donated", "WrittenOff", "Returned"];

    public static bool TryCode(string? value, out string code)
    {
        code = (value ?? string.Empty).Trim().ToUpperInvariant();
        return CodePattern().IsMatch(code);
    }

    /// <summary>A condition code of the Condition master (Core.Condition), or none. The database checks that it exists.</summary>
    public static bool IsConditionCode(string? value) => value is null || (TryCode(value, out var code) && code.Length <= 20);

    public static bool TryTag(string? value, out string tag)
    {
        tag = (value ?? string.Empty).Trim().ToUpperInvariant();
        return TagPattern().IsMatch(tag);
    }
}
