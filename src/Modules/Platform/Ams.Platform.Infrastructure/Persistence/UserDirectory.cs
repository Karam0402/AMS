using Ams.Platform.Application.Abstractions;
using Ams.Platform.Contracts;

namespace Ams.Platform.Infrastructure.Persistence;

internal sealed class UserDirectory(IUserRepository users) : IUserDirectory
{
    public async Task<UserSummary?> GetUserAsync(long userId, CancellationToken cancellationToken)
    {
        var profile = await users.GetProfileAsync(userId, cancellationToken).ConfigureAwait(false);
        return profile is null ? null : new UserSummary(profile.UserId, profile.PublicId, profile.UserName, profile.DisplayName, profile.Email, profile.IsActive);
    }
}
