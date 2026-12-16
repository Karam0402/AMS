using System.Globalization;
using System.Security.Claims;
using Ams.SharedKernel.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Options;

namespace Ams.Infrastructure.Web.Security;

/// <summary>Requires the caller to hold one permission code, e.g. "Platform.Users.Read", or any of several joined with "|".</summary>
public sealed class PermissionRequirement(string permission) : IAuthorizationRequirement
{
    public string Permission { get; } = permission;
}

public sealed class PermissionAuthorizationHandler(IPermissionProvider permissions) : AuthorizationHandler<PermissionRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(requirement);
        var user = context.User;
        if (!int.TryParse(user.FindFirstValue(AmsClaimTypes.TenantId), NumberStyles.None, CultureInfo.InvariantCulture, out var tenantId)
            || !long.TryParse(user.FindFirstValue(AmsClaimTypes.UserId), NumberStyles.None, CultureInfo.InvariantCulture, out var userId))
        {
            return;
        }

        var granted = await permissions.GetPermissionsAsync(tenantId, userId, CancellationToken.None).ConfigureAwait(false);
        if (requirement.Permission.Split('|').Any(granted.Contains))
        {
            context.Succeed(requirement);
        }
    }
}

/// <summary>Builds a policy on demand for any "perm:Module.Resource.Action" policy name.</summary>
public sealed class PermissionPolicyProvider(IOptions<AuthorizationOptions> options) : DefaultAuthorizationPolicyProvider(options)
{
    public const string Prefix = "perm:";

    public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        ArgumentNullException.ThrowIfNull(policyName);
        if (policyName.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements(new PermissionRequirement(policyName[Prefix.Length..]))
                .Build();
        }

        return await base.GetPolicyAsync(policyName).ConfigureAwait(false);
    }
}

public static class PermissionEndpointExtensions
{
    /// <summary>Protects an endpoint with a permission code.</summary>
    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, string permission)
        where TBuilder : IEndpointConventionBuilder => builder.RequireAuthorization(PermissionPolicyProvider.Prefix + permission);

    /// <summary>Protects an endpoint with several permission codes; holding any one of them is enough.</summary>
    public static TBuilder RequireAnyPermission<TBuilder>(this TBuilder builder, params string[] permissions)
        where TBuilder : IEndpointConventionBuilder => builder.RequireAuthorization(PermissionPolicyProvider.Prefix + string.Join('|', permissions));
}
