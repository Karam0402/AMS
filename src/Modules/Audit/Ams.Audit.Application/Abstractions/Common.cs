using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Results;
using Ams.SharedKernel.Security;

namespace Ams.Audit.Application.Abstractions;

internal static class Text
{
    public static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static string? Upper(string? value) => Clean(value)?.ToUpperInvariant();

    public static readonly Error InvalidRowVersion = Error.Validation("INVALID_ROW_VERSION", "The row version is not valid. Reload and try again.", "rowVersion");

    /// <summary>Empty is fine (no concurrency check); anything else must be a valid row version.</summary>
    public static bool TryRowVersion(string? text, out byte[]? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (RowVersion.TryDecode(text, out var bytes))
        {
            value = bytes;
            return true;
        }

        return false;
    }
}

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

public static class AuditPermissions
{
    public const string Read = "Audit.Campaigns.Read";
    public const string Manage = "Audit.Campaigns.Manage";
    public const string Conduct = "Audit.Campaigns.Conduct";
    public const string Approve = "Audit.Campaigns.Approve";
}
