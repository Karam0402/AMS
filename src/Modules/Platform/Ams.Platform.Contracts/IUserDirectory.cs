namespace Ams.Platform.Contracts;

/// <summary>
/// Public contract other modules use to look up users (e.g. to show a technician's name on a ticket).
/// Other modules must never reference Platform's Application, Domain or Infrastructure projects.
/// </summary>
public interface IUserDirectory
{
    Task<UserSummary?> GetUserAsync(long userId, CancellationToken cancellationToken);
}

public sealed record UserSummary(long UserId, Guid PublicId, string UserName, string DisplayName, string? Email, bool IsActive);
