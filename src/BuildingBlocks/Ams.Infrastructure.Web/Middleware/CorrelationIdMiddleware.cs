using Ams.SharedKernel.Context;
using Microsoft.AspNetCore.Http;
using Serilog.Context;

namespace Ams.Infrastructure.Web.Middleware;

/// <summary>
/// Reads X-Correlation-Id from the browser (or creates one), returns it in the response,
/// and attaches it to every log line written during the request.
/// </summary>
public sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Correlation-Id";

    public async Task InvokeAsync(HttpContext context, IRequestContextSetter setter)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(setter);
        var incoming = context.Request.Headers[HeaderName].ToString();
        var correlationId = IsValid(incoming) ? incoming : Guid.NewGuid().ToString("N");

        setter.SetCorrelationId(correlationId);
        setter.SetClientIp(context.Connection.RemoteIpAddress?.ToString());
        setter.SetUserAgent(context.Request.Headers.UserAgent.ToString());
        context.TraceIdentifier = correlationId;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty("CorrelationId", correlationId))
        {
            await next(context).ConfigureAwait(false);
        }
    }

    /// <summary>Accepts 8-64 characters of letters, digits and dashes, so a header cannot inject content into logs.</summary>
    public static bool IsValid(string? value) =>
        !string.IsNullOrEmpty(value) && value.Length is >= 8 and <= 64 && value.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');
}
