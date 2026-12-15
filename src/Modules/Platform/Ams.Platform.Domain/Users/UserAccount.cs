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

    /// <summary>Set after an administrator creates the user or resets the password: the user must choose a new one.</summary>
    public bool MustChangePassword { get; init; }

    /// <summary>When the temporary password stops working (72 hours after it was set).</summary>
    public DateTime? TempPasswordExpiresAt { get; init; }

    /// <summary>The tenant's lockout rule, read with the user at sign-in. Null means use the product default.</summary>
    public int? MaxFailedAttempts { get; init; }

    public int? LockoutMinutes { get; init; }

    /// <summary>True when the user still has a temporary password that has run out.</summary>
    public bool IsTemporaryPasswordExpired(DateTime utcNow) =>
        MustChangePassword && TempPasswordExpiresAt.HasValue && TempPasswordExpiresAt.Value <= utcNow;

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
