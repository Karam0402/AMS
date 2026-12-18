using System.Text.RegularExpressions;
using Ams.Platform.Application.Abstractions;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Results;
using Ams.SharedKernel.Security;

namespace Ams.Platform.Application.Roles;

public interface IRoleService
{
    Task<Result<IReadOnlyList<RoleListItem>>> ListAsync(CancellationToken cancellationToken);

    Task<Result<RoleDetails>> GetAsync(string code, CancellationToken cancellationToken);

    Task<Result<RoleDetails>> SaveAsync(string code, SaveRoleRequest request, CancellationToken cancellationToken);

    Task<Result> DeleteAsync(string code, string? rowVersion, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<PermissionInfo>>> ListPermissionsAsync(CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<ProductLevels>>> ListProductLevelsAsync(CancellationToken cancellationToken);

    Task<Result<EffectiveAccess>> GetEffectiveAccessAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>Roles and the permission catalogue. Escalation and system-role guards live in the stored procedures.</summary>
public sealed partial class RoleService(
    IRoleRepository roles,
    IPermissionCache permissionCache,
    ISecurityEventLogger securityLog,
    IRequestContext requestContext) : IRoleService
{
    private static readonly Error RoleNotFound = Error.NotFound("ROLE_NOT_FOUND", "The role was not found.");

    public async Task<Result<IReadOnlyList<RoleListItem>>> ListAsync(CancellationToken cancellationToken) =>
        Result<IReadOnlyList<RoleListItem>>.Success(await roles.ListAsync(cancellationToken).ConfigureAwait(false));

    public async Task<Result<RoleDetails>> GetAsync(string code, CancellationToken cancellationToken) =>
        TryNormalize(code, out var normalized)
            ? await roles.GetAsync(normalized, cancellationToken).ConfigureAwait(false)
            : RoleNotFound;

    public async Task<Result<RoleDetails>> SaveAsync(string code, SaveRoleRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!TryNormalize(code, out var normalized))
        {
            return Error.Validation("INVALID_ROLE_CODE", "Role codes start with a letter and use capital letters, digits and underscores (2 to 50).", "code");
        }

        if (!TryDecode(request.RowVersion, out var expected))
        {
            return Error.Validation("INVALID_ROW_VERSION", "The row version is not valid. Reload and try again.", "rowVersion");
        }

        var permissions = request.Permissions.Select(p => p.Trim()).Distinct(StringComparer.Ordinal).ToList();
        var description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        var products = request.Products?
            .Where(p => p.Level > 0)
            .Select(p => new RoleProductLevel(p.Product.Trim().ToUpperInvariant(), p.Level))
            .ToList();
        var created = await roles.SaveAsync(normalized, request.Name.Trim(), description, permissions, products, expected, cancellationToken).ConfigureAwait(false);
        permissionCache.InvalidateTenant(TenantId);
        await LogAsync(SecurityEventTypes.RoleSaved, $"{(created ? "Created" : "Updated")} role {normalized} with {permissions.Count} permissions", cancellationToken).ConfigureAwait(false);
        return await roles.GetAsync(normalized, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result> DeleteAsync(string code, string? rowVersion, CancellationToken cancellationToken)
    {
        if (!TryNormalize(code, out var normalized))
        {
            return Result.Failure(RoleNotFound);
        }

        if (!TryDecode(rowVersion, out var expected))
        {
            return Result.Failure(Error.Validation("INVALID_ROW_VERSION", "The row version is not valid. Reload and try again.", "rowVersion"));
        }

        await roles.DeleteAsync(normalized, expected, cancellationToken).ConfigureAwait(false);
        permissionCache.InvalidateTenant(TenantId);
        await LogAsync(SecurityEventTypes.RoleDeleted, $"Deleted role {normalized}", cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<PermissionInfo>>> ListPermissionsAsync(CancellationToken cancellationToken) =>
        Result<IReadOnlyList<PermissionInfo>>.Success(await roles.ListPermissionsAsync(cancellationToken).ConfigureAwait(false));

    public async Task<Result<IReadOnlyList<ProductLevels>>> ListProductLevelsAsync(CancellationToken cancellationToken) =>
        Result<IReadOnlyList<ProductLevels>>.Success(await roles.ListProductLevelsAsync(cancellationToken).ConfigureAwait(false));

    public async Task<Result<EffectiveAccess>> GetEffectiveAccessAsync(Guid userId, CancellationToken cancellationToken) =>
        Result<EffectiveAccess>.Success(await roles.GetEffectiveAccessAsync(userId, cancellationToken).ConfigureAwait(false));

    internal static bool TryNormalize(string? code, out string normalized)
    {
        normalized = code?.Trim().ToUpperInvariant() ?? string.Empty;
        return RoleCode().IsMatch(normalized);
    }

    private static bool TryDecode(string? text, out byte[]? value)
    {
        value = null;
        if (string.IsNullOrEmpty(text))
        {
            return true;
        }

        if (!RowVersion.TryDecode(text, out var decoded))
        {
            return false;
        }

        value = decoded;
        return true;
    }

    [GeneratedRegex("^[A-Z][A-Z0-9_]{1,49}$", RegexOptions.CultureInvariant)]
    private static partial Regex RoleCode();

    private int TenantId => requestContext.TenantId ?? throw new InvalidOperationException("No tenant in the request context.");

    private Task LogAsync(string type, string detail, CancellationToken cancellationToken) =>
        securityLog.LogAsync(new SecurityEvent(type, true, requestContext.TenantId, requestContext.UserId, requestContext.UserName, detail), cancellationToken);
}
