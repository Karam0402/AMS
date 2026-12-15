using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Results;
using Ams.SharedKernel.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Ams.Infrastructure.Web.Security;

/// <summary>Marks an endpoint a user may call while they still have to change their password.</summary>
public sealed class AllowWhilePasswordChangeRequiredAttribute : Attribute;

public static class PasswordChangeGateExtensions
{
    public static TBuilder AllowWhilePasswordChangeRequired<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new AllowWhilePasswordChangeRequiredAttribute());
}

/// <summary>
/// While the access token carries the password-change claim (temporary password after an admin created the user or
/// reset the password), every endpoint except those marked <see cref="AllowWhilePasswordChangeRequiredAttribute"/>
/// answers 403 PASSWORD_CHANGE_REQUIRED.
/// </summary>
public sealed class PasswordChangeGateMiddleware(RequestDelegate next)
{
    public static readonly Error PasswordChangeRequired =
        Error.Forbidden("PASSWORD_CHANGE_REQUIRED", "Change your temporary password to continue.");

    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.User.Identity?.IsAuthenticated == true
            && context.User.FindFirst(AmsClaimTypes.PasswordChangeRequired)?.Value == "1"
            && context.GetEndpoint() is { } endpoint
            && endpoint.Metadata.GetMetadata<AllowWhilePasswordChangeRequiredAttribute>() is null)
        {
            var correlationId = context.RequestServices.GetService<IRequestContext>()?.CorrelationId;
            context.Features.Set(new Middleware.ApiErrorFeature(PasswordChangeRequired.Code, PasswordChangeRequired.Message, null));
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(ApiResponse.Fail([PasswordChangeRequired], correlationId)).ConfigureAwait(false);
            return;
        }

        await next(context).ConfigureAwait(false);
    }
}
