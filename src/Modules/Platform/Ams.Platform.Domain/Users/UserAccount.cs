namespace Ams.Platform.Domain.Users;

/// <summary>A person who signs in to AMS within one tenant.</summary>
public sealed class UserAccount
{
    public long UserId { get; init; }

    public Guid PublicId { get; init; }

    public int TenantId { get; init; }

    public required string UserName { get; init; }

    public required string DisplayName { get; init; }

    public string? Email { get; init; }

    public string? PasswordHash { get; init; }

    public bool IsActive { get; init; }

    public int AccessFailedCount { get; init; }

    public DateTime? LockoutEndUtc { get; init; }

    public bool IsLockedOut(DateTime utcNow) => LockoutEndUtc.HasValue && LockoutEndUtc.Value > utcNow;

    /// <summary>Why this user may not sign in right now, or null if they may.</summary>
    public SignInBlock? GetSignInBlock(DateTime utcNow)
    {
        if (!IsActive)
        {
            return SignInBlock.Inactive;
        }

        if (IsLockedOut(utcNow))
        {
            return SignInBlock.LockedOut;
        }

        return string.IsNullOrEmpty(PasswordHash) ? SignInBlock.NoPassword : null;
    }

    /// <summary>Normalises a user name the same way the database does (upper-case invariant).</summary>
    public static string Normalize(string userName)
    {
        ArgumentNullException.ThrowIfNull(userName);
        return userName.Trim().ToUpperInvariant();
    }
}

public enum SignInBlock
{
    Inactive,
    LockedOut,
    NoPassword,
}
