using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Results;
using Ams.SharedKernel.Security;

namespace Ams.Reporting.Application;

/// <summary>What the signed-in caller may do in this module, read once per request.</summary>
public interface ICallerAccess
{
    Task<bool> HasAsync(string permission, CancellationToken cancellationToken);
}

internal sealed class CallerAccess(IPermissionProvider permissions, IRequestContext context) : ICallerAccess
{
    private IReadOnlySet<string>? _granted;

    public async Task<bool> HasAsync(string permission, CancellationToken cancellationToken)
    {
        if (context.TenantId is not int tenantId || context.UserId is not long userId)
        {
            return false;
        }

        _granted ??= await permissions.GetPermissionsAsync(tenantId, userId, cancellationToken).ConfigureAwait(false);
        return _granted.Contains(permission);
    }
}

public static class ReportingPermissions
{
    public const string View = "Reporting.Reports.View";
}
