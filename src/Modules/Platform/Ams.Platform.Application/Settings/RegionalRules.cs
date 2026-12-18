namespace Ams.Platform.Application.Settings;

/// <summary>Checks shared by organisation settings and the user master: language, currency, time zone and default screen.</summary>
public static class RegionalRules
{
    public const string LanguagePattern = "^[a-z]{2}(-[A-Z]{2})?$";
    public const string CurrencyPattern = "^[A-Z]{3}$";
    public const string ScreenPattern = "^/[a-z0-9/-]{0,99}$";

    /// <summary>Windows ids ("India Standard Time") and IANA ids ("Asia/Kolkata") are both accepted, whichever OS the API runs on.</summary>
    public static bool IsKnownTimeZone(string? id) =>
        !string.IsNullOrWhiteSpace(id)
        && (TimeZoneInfo.TryFindSystemTimeZoneById(id, out _)
            || TimeZoneInfo.TryConvertWindowsIdToIanaId(id, out _)
            || TimeZoneInfo.TryConvertIanaIdToWindowsId(id, out _));
}
