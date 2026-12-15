using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Ams.Infrastructure.Web.Validation;

/// <summary>Runs the FluentValidation validator for the request body before the endpoint executes.</summary>
public sealed class ValidationFilter<TRequest> : IEndpointFilter
    where TRequest : class
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var validator = context.HttpContext.RequestServices.GetService<IValidator<TRequest>>();
        var request = context.Arguments.OfType<TRequest>().FirstOrDefault();
        if (validator is not null && request is not null)
        {
            // Throws ValidationException; GlobalExceptionHandler returns 400 with field errors.
            await validator.ValidateAndThrowAsync(request, context.HttpContext.RequestAborted).ConfigureAwait(false);
        }

        return await next(context).ConfigureAwait(false);
    }
}

public static class ValidationExtensions
{
    public static RouteHandlerBuilder Validate<TRequest>(this RouteHandlerBuilder builder)
        where TRequest : class => builder.AddEndpointFilter<ValidationFilter<TRequest>>();
}
