using Ams.Platform.Application.Abstractions;
using Microsoft.AspNetCore.Identity;

namespace Ams.Platform.Infrastructure.Security;

/// <summary>PBKDF2 password hashing (ASP.NET Core Identity v3 format).</summary>
internal sealed class PasswordService : IPasswordService
{
    private static readonly object HashSubject = new();
    private readonly PasswordHasher<object> _hasher = new();

    public string Hash(string password) => _hasher.HashPassword(HashSubject, password);

    public PasswordCheck Verify(string hash, string password)
    {
        try
        {
            return _hasher.VerifyHashedPassword(HashSubject, hash, password) switch
            {
                PasswordVerificationResult.Success => PasswordCheck.Success,
                PasswordVerificationResult.SuccessRehashNeeded => PasswordCheck.SuccessRehashNeeded,
                _ => PasswordCheck.Failed,
            };
        }
        catch (FormatException)
        {
            return PasswordCheck.Failed;
        }
    }
}
