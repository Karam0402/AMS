using System.Globalization;
using System.Security.Claims;
using Ams.Infrastructure.Web.Context;
using Ams.Infrastructure.Web.Modules;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Serilog.Context;

namespace Ams.Infrastructure.Web.Middleware;

/// <summary>
/// Copies tenant and user from the validated JWT into the request context. The tenant comes only from the
/// signed token, never from headers, route or body.
/// </summary>
public sealed class RequestContextMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, RequestContext requestContext)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(requestContext);
        var user = context.User;
        if (user.Identity?.IsAuthenticated == true
            && int.TryParse(user.FindFirstValue(AmsClaimTypes.TenantId), NumberStyles.None, CultureInfo.InvariantCulture, out var tenantId)
            && long.TryParse(user.FindFirstValue(AmsClaimTypes.UserId), NumberStyles.None, CultureInfo.InvariantCulture, out var userId))
        {
            ((IRequestContextSetter)requestContext).SetCaller(tenantId, userId, user.FindFirstValue(AmsClaimTypes.UserName));
        }

        var endpoint = context.GetEndpoint();
        requestContext.Module = endpoint?.Metadata.GetMetadata<ModuleMetadata>()?.Name;
        requestContext.ApiIdentifier = endpoint?.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName
            ?? (endpoint as RouteEndpoint)?.RoutePattern.RawText;

        using (LogContext.PushProperty("TenantId", requestContext.TenantId))
        using (LogContext.PushProperty("UserId", requestContext.UserId))
        using (LogContext.PushProperty("Module", requestContext.Module))
        {
            await next(context).ConfigureAwait(false);
        }
    }
}
