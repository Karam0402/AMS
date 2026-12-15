namespace Ams.SharedKernel.Security;

/// <summary>Returns the permission codes (Module.Resource.Action) granted to a user.</summary>
public interface IPermissionProvider
{
    Task<IReadOnlySet<string>> GetPermissionsAsync(int tenantId, long userId, CancellationToken cancellationToken);
}

/// <summary>Drops cached permissions, so changes to roles or the permission catalogue apply at once on this server.</summary>
public interface IPermissionCache
{
    void InvalidateTenant(int tenantId);
}
