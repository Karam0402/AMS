using Ams.Infrastructure.Web.Middleware;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Results;
using Microsoft.AspNetCore.Http;

namespace Ams.Infrastructure.Web;

/// <summary>Turns application results into the standard envelope and HTTP status.</summary>
public static class ResultHttpMapping
{
    public static int ToStatusCode(ErrorType type) => type switch
    {
        ErrorType.Validation => StatusCodes.Status400BadRequest,
        ErrorType.NotFound => StatusCodes.Status404NotFound,
        ErrorType.Conflict => StatusCodes.Status409Conflict,
        ErrorType.Forbidden => StatusCodes.Status403Forbidden,
        ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
        ErrorType.TooManyRequests => StatusCodes.Status429TooManyRequests,
        _ => StatusCodes.Status400BadRequest,
    };

    public static IResult ToHttpResult<T>(this Result<T> result, HttpContext httpContext, IRequestContext requestContext, Func<T, PageInfo?>? page = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(requestContext);
        if (result.IsSuccess)
        {
            return TypedResults.Ok(ApiResponse.Ok(result.Value, requestContext.CorrelationId, page?.Invoke(result.Value)));
        }

        return Failure(result, httpContext, requestContext);
    }

    public static IResult ToHttpResult(this Result result, HttpContext httpContext, IRequestContext requestContext)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(requestContext);
        return result.IsSuccess
            ? TypedResults.Ok(ApiResponse.Ok<object?>(null, requestContext.CorrelationId))
            : Failure(result, httpContext, requestContext);
    }

    private static IResult Failure(Result result, HttpContext httpContext, IRequestContext requestContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        var first = result.FirstError;
        httpContext.Features.Set(new ApiErrorFeature(first.Code, first.Message, null));
        return TypedResults.Json(ApiResponse.Fail(result.Errors, requestContext.CorrelationId), statusCode: ToStatusCode(first.Type));
    }
}
