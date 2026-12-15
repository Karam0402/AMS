using System.Reflection;

namespace Ams.Platform.Domain.Users;

/// <summary>Why a new password was refused.</summary>
public enum PasswordRuleViolation
{
    TooShort,
    TooLong,
    TooFewCharacterKinds,
    ContainsUserName,
    Common,
}

/// <summary>
/// Rules for a new password: at least the tenant's minimum length (never under 10), at most 128 characters,
/// three of four character kinds (lower, upper, digit, symbol), not containing the user name, and not a common
/// password, including a common word with digits or symbols added at the end. Reuse of recent passwords is checked
/// separately, because it needs the stored hashes.
/// </summary>
public static class PasswordPolicy
{
    public const int MinimumLength = 10;
    public const int MaximumLength = 128;

    private static readonly Lazy<HashSet<string>> CommonPasswords = new(LoadCommonPasswords);

    public static IReadOnlyList<PasswordRuleViolation> Check(string password, string? userName, int minimumLength = MinimumLength)
    {
        ArgumentNullException.ThrowIfNull(password);
        var violations = new List<PasswordRuleViolation>();
        var minimum = Math.Max(minimumLength, MinimumLength);
        if (password.Length < minimum)
        {
            violations.Add(PasswordRuleViolation.TooShort);
        }

        if (password.Length > MaximumLength)
        {
            violations.Add(PasswordRuleViolation.TooLong);
        }

        if (CountKinds(password) < 3)
        {
            violations.Add(PasswordRuleViolation.TooFewCharacterKinds);
        }

        var name = userName?.Trim();
        if (!string.IsNullOrEmpty(name) && name.Length >= 3 && password.Contains(name, StringComparison.OrdinalIgnoreCase))
        {
            violations.Add(PasswordRuleViolation.ContainsUserName);
        }

        if (IsCommon(password))
        {
            violations.Add(PasswordRuleViolation.Common);
        }

        return violations;
    }

    /// <summary>A plain-language message for each rule, shown to the user.</summary>
    public static string Describe(PasswordRuleViolation violation, int minimumLength = MinimumLength) => violation switch
    {
        PasswordRuleViolation.TooShort => $"Use at least {Math.Max(minimumLength, MinimumLength)} characters.",
        PasswordRuleViolation.TooLong => $"Use at most {MaximumLength} characters.",
        PasswordRuleViolation.TooFewCharacterKinds => "Mix at least three of: lower-case letters, capital letters, digits and symbols.",
        PasswordRuleViolation.ContainsUserName => "Do not include your user name.",
        PasswordRuleViolation.Common => "This password is too common. Choose something harder to guess.",
        _ => "The password does not meet the rules.",
    };

    private static int CountKinds(string password)
    {
        bool lower = false, upper = false, digit = false, symbol = false;
        foreach (var c in password)
        {
            if (char.IsLower(c))
            {
                lower = true;
            }
            else if (char.IsUpper(c))
            {
                upper = true;
            }
            else if (char.IsDigit(c))
            {
                digit = true;
            }
            else
            {
                symbol = true;
            }
        }

        return (lower ? 1 : 0) + (upper ? 1 : 0) + (digit ? 1 : 0) + (symbol ? 1 : 0);
    }

    private static bool IsCommon(string password)
    {
        var lowered = password.ToLowerInvariant();
        if (CommonPasswords.Value.Contains(lowered))
        {
            return true;
        }

        // "Password2025!" is "password" with a suffix: strip trailing digits and symbols and look again.
        var end = lowered.Length;
        while (end > 0 && !char.IsLetter(lowered[end - 1]))
        {
            end--;
        }

        return end >= 6 && end < lowered.Length && CommonPasswords.Value.Contains(lowered[..end]);
    }

    private static HashSet<string> LoadCommonPasswords()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Ams.Platform.Domain.common-passwords.txt")
            ?? throw new InvalidOperationException("The common-password list is missing from the build.");
        using var reader = new StreamReader(stream);
        var set = new HashSet<string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length > 0)
            {
                set.Add(line);
            }
        }

        return set;
    }
}
