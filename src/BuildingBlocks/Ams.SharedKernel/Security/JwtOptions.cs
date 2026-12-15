namespace Ams.SharedKernel.Security;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "ams";

    public string Audience { get; set; } = "ams-clients";

    /// <summary>HMAC-SHA256 signing key, at least 32 bytes. Supply from a secret store, never from source control.</summary>
    public string SigningKey { get; set; } = string.Empty;

    public int AccessTokenMinutes { get; set; } = 15;

    public int RefreshTokenDays { get; set; } = 7;
}
