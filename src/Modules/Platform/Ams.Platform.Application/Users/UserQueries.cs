using Ams.Platform.Application.Abstractions;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Results;

namespace Ams.Platform.Application.Users;

public sealed record CurrentUserResponse(UserProfile Profile, IReadOnlyList<string> Permissions);

public interface IUserQueries
{
    Task<Result<CurrentUserResponse>> GetCurrentUserAsync(CancellationToken cancellationToken);

    Task<Result<PagedList<UserListItem>>> ListAsync(string? search, int page, int pageSize, CancellationToken cancellationToken);
}

public sealed class UserQueries(IUserRepository users, IRequestContext requestContext) : IUserQueries
{
    public async Task<Result<CurrentUserResponse>> GetCurrentUserAsync(CancellationToken cancellationToken)
    {
        if (requestContext.UserId is not long userId)
        {
            return Error.Unauthorized("UNAUTHENTICATED", "Sign in to continue.");
        }

        var profile = await users.GetProfileAsync(userId, cancellationToken).ConfigureAwait(false);
        if (profile is null)
        {
            return Error.NotFound("USER_NOT_FOUND", "User not found.");
        }

        var permissions = await users.GetPermissionsAsync(userId, cancellationToken).ConfigureAwait(false);
        return new CurrentUserResponse(profile, permissions.Order(StringComparer.Ordinal).ToList());
    }

    public async Task<Result<PagedList<UserListItem>>> ListAsync(string? search, int page, int pageSize, CancellationToken cancellationToken)
    {
        if (search?.Length > 100)
        {
            return Error.Validation("SEARCH_TOO_LONG", "Search text can be at most 100 characters.", "search");
        }

        return await users.ListAsync(search, Math.Max(page, 1), Math.Clamp(pageSize, 1, 200), cancellationToken).ConfigureAwait(false);
    }
}
