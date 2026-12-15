namespace Ams.SharedKernel.Security;

/// <summary>Claim names used in AMS access tokens.</summary>
public static class AmsClaimTypes
{
    public const string UserId = "uid";
    public const string TenantId = "tid";
    public const string TenantCode = "tcode";
    public const string UserName = "uname";

    /// <summary>The sign-in session (refresh-token family) the access token belongs to.</summary>
    public const string SessionId = "sid";

    /// <summary>Present with value "1" while the user must change their password before doing anything else.</summary>
    public const string PasswordChangeRequired = "pwdchg";
}
