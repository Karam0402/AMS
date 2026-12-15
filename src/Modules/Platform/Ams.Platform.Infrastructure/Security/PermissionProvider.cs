using Ams.Platform.Application.Abstractions;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Security;
using Microsoft.Extensions.Caching.Memory;

namespace Ams.Platform.Infrastructure.Security;

/// <summary>
/// Loads a user's permissions from the database and caches them briefly, so authorization does not hit SQL on every request.
/// Role changes take effect within the cache lifetime (60 seconds), or at once on this server after <see cref="InvalidateTenant"/>.
/// </summary>
internal sealed class PermissionProvider(IUserRepository users, IRequestContext requestContext, IMemoryCache cache) : IPermissionProvider, IPermissionCache
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

    public async Task<IReadOnlySet<string>> GetPermissionsAsync(int tenantId, long userId, CancellationToken cancellationToken)
    {
        // Permissions are only ever loaded for the caller, inside the caller's tenant connection.
        if (requestContext.TenantId != tenantId || requestContext.UserId != userId)
        {
            return new HashSet<string>();
        }

        var generation = cache.Get<long>(GenerationKey(tenantId));
        var key = $"perm:{tenantId}:{generation}:{userId}";
        if (cache.TryGetValue(key, out IReadOnlySet<string>? cached) && cached is not null)
        {
            return cached;
        }

        var permissions = await users.GetPermissionsAsync(userId, cancellationToken).ConfigureAwait(false);
        cache.Set(key, permissions, Lifetime);
        return permissions;
    }

    public void InvalidateTenant(int tenantId)
    {
        // Bumping the tenant's generation orphans every cached entry for it; they expire on their own.
        var key = GenerationKey(tenantId);
        cache.Set(key, cache.Get<long>(key) + 1);
    }

    private static string GenerationKey(int tenantId) => $"permgen:{tenantId}";
}
