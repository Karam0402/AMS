namespace Ams.SharedKernel.Security;

/// <summary>Returns the permission codes (Module.Resource.Action) granted to a user.</summary>
public interface IPermissionProvider
{
    Task<IReadOnlySet<string>> GetPermissionsAsync(int tenantId, long userId, CancellationToken cancellationToken);
}
