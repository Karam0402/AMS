using System.Diagnostics;
using System.Text;
using Ams.Infrastructure.Logging;
using Ams.Infrastructure.Web.Context;
using Ams.SharedKernel.Logging;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;

namespace Ams.Infrastructure.Web.Middleware;

/// <summary>Records every /api call in Logging.ApiExecutionLog, with sensitive request fields masked.</summary>
public sealed class ApiLoggingMiddleware(RequestDelegate next, IExecutionLogSink sink, ISensitiveDataMasker masker, IOptions<LoggingOptions> options)
{
    public async Task InvokeAsync(HttpContext context, RequestContext requestContext)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(requestContext);
        if (!context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        var requestAt = DateTime.UtcNow;
        var stopwatch = Stopwatch.StartNew();
        var payload = await ReadPayloadAsync(context.Request).ConfigureAwait(false);
        Exception? failure = null;
        try
        {
            await next(context).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            failure = ex;
            throw;
        }
        finally
        {
            stopwatch.Stop();
            var error = context.Features.Get<ApiErrorFeature>();
            var status = failure is null ? context.Response.StatusCode : StatusCodes.Status500InternalServerError;
            sink.Write(new ApiExecutionLogEntry
            {
                TenantId = requestContext.TenantId,
                UserId = requestContext.UserId,
                CorrelationId = requestContext.CorrelationId,
                ApiName = requestContext.ApiIdentifier ?? context.Request.Path.Value ?? "unknown",
                ApiIdentifier = (context.GetEndpoint() as Microsoft.AspNetCore.Routing.RouteEndpoint)?.RoutePattern.RawText,
                Module = requestContext.Module,
                HttpMethod = context.Request.Method,
                Path = context.Request.Path.Value ?? string.Empty,
                QueryString = masker.MaskQueryString(context.Request.QueryString.Value),
                RequestAt = requestAt,
                ResponseAt = requestAt.AddTicks(stopwatch.Elapsed.Ticks),
                DurationMs = (int)stopwatch.ElapsedMilliseconds,
                StatusCode = status,
                IsSuccess = status < 400,
                RequestPayload = masker.MaskJson(payload),
                ErrorCode = error?.Code,
                ErrorMessage = error?.Message,
                ExceptionDetail = error?.ExceptionDetail,
                ClientIp = requestContext.ClientIp,
                UserAgent = context.Request.Headers.UserAgent.ToString(),
            });
        }
    }

    private async Task<string?> ReadPayloadAsync(HttpRequest request)
    {
        if (request.ContentLength is null or 0 || request.ContentType?.Contains("json", StringComparison.OrdinalIgnoreCase) != true)
        {
            return null;
        }

        // Never buffer large bodies (uploads) just for logging.
        var max = options.Value.MaxPayloadLength * 4;
        if (request.ContentLength > max)
        {
            return $"[{request.ContentLength} bytes, not logged]";
        }

        request.EnableBuffering();
        using var reader = new StreamReader(request.Body, Encoding.UTF8, leaveOpen: true);
        var body = await reader.ReadToEndAsync(request.HttpContext.RequestAborted).ConfigureAwait(false);
        request.Body.Position = 0;
        return body;
    }
}

/// <summary>Set by the exception handler so the API log records the error that was returned.</summary>
public sealed record ApiErrorFeature(string Code, string Message, string? ExceptionDetail);
