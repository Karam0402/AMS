using Ams.Infrastructure.Data.Sql;
using Ams.Infrastructure.Web;
using Ams.Infrastructure.Web.Security;
using Ams.Platform.Application.Abstractions;
using Ams.Platform.Application.Logs;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Ams.Platform.Api.Endpoints;

internal static class LogEndpoints
{
    private static readonly HashSet<string> Levels = new(StringComparer.Ordinal) { "Debug", "Information", "Warning", "Error" };

    public static void MapLogEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/platform/logs/trace/{correlationId}", async (string correlationId, ILogQueries queries, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await queries.GetTraceAsync(correlationId, ct)).ToHttpResult(http, ctx))
            .RequirePermission("Platform.Logs.Read")
            .WithName("Platform.Logs.Trace")
            .WithSummary("Everything recorded for one correlation ID: API calls, stored procedures, audit, security and client logs.")
            .Produces<ApiResponse<RequestTrace>>();

        api.MapPost("/client-logs", async (IReadOnlyList<ClientLogEntry> entries, IStoredProcedureExecutor sp, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
            {
                // Browser errors and timings. Capped to 50 entries per call; unknown levels are recorded as Information.
                foreach (var entry in entries.Take(50))
                {
                    await sp.ExecuteAsync(
                        new SpCommand("Logging.usp_ClientLog_Insert", new
                        {
                            Level = entry.Level is not null && Levels.Contains(entry.Level) ? entry.Level : "Information",
                            Message = entry.Message ?? string.Empty,
                            entry.Url,
                            entry.Detail,
                            OccurredAt = entry.OccurredAt ?? DateTime.UtcNow,
                            ClientCorrelationId = entry.CorrelationId is not null && Ams.Infrastructure.Web.Middleware.CorrelationIdMiddleware.IsValid(entry.CorrelationId) ? entry.CorrelationId : null,
                        }),
                        ct);
                }

                return Ams.SharedKernel.Results.Result.Success().ToHttpResult(http, ctx);
            })
            .RequireAuthorization()
            .WithName("Platform.ClientLogs.Write")
            .WithSummary("Record browser-side errors and timings, linked by correlation ID.");
    }
}

public sealed record ClientLogEntry(string? Level, string? Message, string? Url, string? Detail, DateTime? OccurredAt, string? CorrelationId);
