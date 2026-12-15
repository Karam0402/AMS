using Ams.Infrastructure.Web.Middleware;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Results;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Ams.Infrastructure.Web.Errors;

/// <summary>
/// The single place where exceptions become HTTP responses. Business errors keep their code and message;
/// anything unexpected becomes a generic 500 so internals (SQL, stack traces) never reach the client.
/// </summary>
public sealed partial class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        var correlationId = httpContext.RequestServices.GetRequiredService<IRequestContext>().CorrelationId;
        IReadOnlyList<Error> errors;
        int status;
        string? detail = null;

        switch (exception)
        {
            case AmsException ams:
                errors = [ams.Error];
                status = ResultHttpMapping.ToStatusCode(ams.Error.Type);
                LogBusinessError(logger, ams.Error.Code, ams.Error.Message);
                break;
            case ValidationException validation:
                // FluentValidation's built-in codes (e.g. "NotEmptyValidator") are replaced with one stable code.
                errors = validation.Errors
                    .Select(e => Error.Validation(
                        string.IsNullOrEmpty(e.ErrorCode) || e.ErrorCode.EndsWith("Validator", StringComparison.Ordinal) ? "VALIDATION_FAILED" : e.ErrorCode,
                        e.ErrorMessage,
                        e.PropertyName))
                    .ToList();
                status = StatusCodes.Status400BadRequest;
                break;
            case BadHttpRequestException bad:
                errors = [Error.Validation("BAD_REQUEST", "The request could not be read.")];
                status = bad.StatusCode;
                break;
            case OperationCanceledException when httpContext.RequestAborted.IsCancellationRequested:
                errors = [Error.Failure("REQUEST_CANCELLED", "The request was cancelled.")];
                status = 499;
                break;
            default:
                errors = [Error.Failure("INTERNAL_ERROR", "An unexpected error occurred. Quote the correlation ID when contacting support.")];
                status = StatusCodes.Status500InternalServerError;
                detail = exception.ToString();
                LogUnhandled(logger, exception, correlationId);
                break;
        }

        httpContext.Features.Set(new ApiErrorFeature(errors[0].Code, errors[0].Message, detail));
        httpContext.Response.StatusCode = status;
        await httpContext.Response.WriteAsJsonAsync(ApiResponse.Fail(errors, correlationId), cancellationToken).ConfigureAwait(false);
        return true;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Business error {Code}: {Message}")]
    private static partial void LogBusinessError(ILogger logger, string code, string message);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception for correlation {CorrelationId}")]
    private static partial void LogUnhandled(ILogger logger, Exception exception, string correlationId);
}
