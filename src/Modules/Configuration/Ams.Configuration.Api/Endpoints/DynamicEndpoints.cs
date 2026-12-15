using System.Text.Json;
using Ams.Configuration.Application.Abstractions;
using Ams.Configuration.Application.Endpoints;
using Ams.Infrastructure.Web;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Ams.Configuration.Api.Endpoints;

/// <summary>The runtime for tenant-designed endpoints: /api/v1/dyn/{code} and /api/v1/dyn/{code}/{id}.</summary>
internal static class DynamicEndpoints
{
    private const long MaxBodyBytes = 1_048_576;

    public static void MapDynamicEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapMethods("/dyn/{code}/{id?}", ["GET", "POST", "PUT", "DELETE"], ExecuteAsync)
            .RequireAuthorization()
            .WithTags("Dynamic API")
            .WithName("Dynamic.Execute")
            .WithSummary("Call a published dynamic endpoint. Requires the endpoint's permission Dyn.{code}.Execute.")
            .Produces<ApiResponse<object>>();
    }

    private static async Task<IResult> ExecuteAsync(string code, string? id, IDynamicApiService service, HttpContext http, IRequestContext ctx, CancellationToken ct)
    {
        JsonElement? body = null;
        if (HttpMethods.IsPost(http.Request.Method) || HttpMethods.IsPut(http.Request.Method))
        {
            var read = await ReadBodyAsync(http.Request, ct);
            if (read.IsFailure)
            {
                return Result<DynamicResult>.Failure(read.Errors).ToHttpResult(http, ctx);
            }

            body = read.Value;
        }

        var query = http.Request.Query.ToDictionary(q => q.Key, q => (string?)q.Value.ToString(), StringComparer.OrdinalIgnoreCase);
        var result = await service.ExecuteAsync(new DynamicRequest(code, http.Request.Method, id, query, body), ct);
        if (result.IsFailure)
        {
            return result.ToHttpResult(http, ctx);
        }

        return Result<object?>.Success(result.Value.Data).ToHttpResult(http, ctx, _ => result.Value.Page);
    }

    private static async Task<Result<JsonElement?>> ReadBodyAsync(HttpRequest request, CancellationToken ct)
    {
        if (request.ContentLength > MaxBodyBytes)
        {
            return Error.Validation("BODY_TOO_LARGE", "The request body can be at most 1 MB.", "body");
        }

        if (request.ContentLength == 0 || (request.ContentLength is null && !request.Headers.TransferEncoding.Any()))
        {
            return Result<JsonElement?>.Success(null);
        }

        try
        {
            using var document = await JsonDocument.ParseAsync(request.Body, cancellationToken: ct);
            return (JsonElement?)document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return Error.Validation("INVALID_JSON", "The request body is not valid JSON.", "body");
        }
    }
}
