using System.Text.RegularExpressions;

namespace Ams.Maintenance.Domain;

public static partial class Codes
{
    // No slash: codes and numbers appear in URLs.
    [GeneratedRegex("^[A-Z0-9][A-Z0-9._-]{0,49}$", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();

    [GeneratedRegex("^[A-Z0-9][A-Z0-9._-]{0,59}$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern();

    public static bool TryCode(string? value, out string code)
    {
        code = (value ?? string.Empty).Trim().ToUpperInvariant();
        return CodePattern().IsMatch(code);
    }

    /// <summary>Work order, ticket and asset numbers.</summary>
    public static bool TryNumber(string? value, out string number)
    {
        number = (value ?? string.Empty).Trim().ToUpperInvariant();
        return NumberPattern().IsMatch(number);
    }
}
