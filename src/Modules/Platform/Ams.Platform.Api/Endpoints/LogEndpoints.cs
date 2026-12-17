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

        MapLists(api);
        MapExports(api);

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

    private static LogWindow Window(DateTime? from, DateTime? to, long? before, int? pageSize) => new(from, to, before, pageSize);

    private static void MapLists(IEndpointRouteBuilder api)
    {
        var logs = api.MapGroup("/platform/logs").WithTags("Logs and audit");

        logs.MapGet("/api", async (DateTime? from, DateTime? to, long? before, int? pageSize, string? user, string? endpoint, short? minStatus, short? maxStatus,
                int? minDurationMs, bool? failedOnly, ILogQueries queries, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await queries.ListApiLogsAsync(new ApiLogFilter(user, endpoint, minStatus, maxStatus, minDurationMs, failedOnly ?? false), Window(from, to, before, pageSize), ct)).ToHttpResult(http, ctx))
            .RequirePermission("Platform.Logs.Read")
            .WithName("Platform.Logs.Api")
            .WithSummary("API calls, newest first. Default range: last 24 hours. Pass nextCursor back as 'before' for the next page.")
            .Produces<ApiResponse<LogPage<ApiLogRow>>>();

        logs.MapGet("/database", async (DateTime? from, DateTime? to, long? before, int? pageSize, string? procedure, int? minDurationMs, bool? failedOnly,
                ILogQueries queries, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await queries.ListDbLogsAsync(new DbLogFilter(procedure, minDurationMs, failedOnly ?? false), Window(from, to, before, pageSize), ct)).ToHttpResult(http, ctx))
            .RequirePermission("Platform.Logs.Read")
            .WithName("Platform.Logs.Database")
            .WithSummary("Stored procedure calls, newest first. Filter by procedure name prefix, slower than N ms, failed only.")
            .Produces<ApiResponse<LogPage<DbLogRow>>>();

        logs.MapGet("/security", async (DateTime? from, DateTime? to, long? before, int? pageSize, string? user, string? eventType, bool? failedOnly,
                ILogQueries queries, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await queries.ListSecurityEventsAsync(new SecurityEventFilter(user, eventType, failedOnly ?? false), Window(from, to, before, pageSize), ct)).ToHttpResult(http, ctx))
            .RequirePermission("Platform.Logs.Read")
            .WithName("Platform.Logs.Security")
            .WithSummary("Sign-ins, lockouts, password and role changes and other security events, newest first.")
            .Produces<ApiResponse<LogPage<SecurityEventRow>>>();

        logs.MapGet("/retention", async (ILogQueries queries, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await queries.GetRetentionStatusAsync(ct)).ToHttpResult(http, ctx))
            .RequirePermission("Platform.Logs.Read")
            .WithName("Platform.Logs.Retention")
            .WithSummary("How long each kind of log is kept, and the last two weeks of nightly clean-ups.")
            .Produces<ApiResponse<RetentionStatus>>();

        var audit = api.MapGroup("/platform/audit").WithTags("Logs and audit");

        audit.MapGet("", async (DateTime? from, DateTime? to, long? before, int? pageSize, string? user, string? module, string? entityType, string? entityId, string? action, string? q,
                ILogQueries queries, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await queries.ListAuditAsync(new AuditFilter(user, module, entityType, entityId, action, q), Window(from, to, before, pageSize), ct)).ToHttpResult(http, ctx))
            .RequirePermission("Platform.Audit.Read")
            .WithName("Platform.Audit.List")
            .WithSummary("Who changed what: business audit history, newest first, with old and new values.")
            .Produces<ApiResponse<LogPage<AuditRow>>>();

        audit.MapGet("/history", async (string module, string entityType, string entityId, long? before, int? pageSize,
                ILogQueries queries, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await queries.EntityHistoryAsync(module, entityType, entityId, before, pageSize, ct)).ToHttpResult(http, ctx))
            .RequirePermission("Platform.Audit.Read")
            .WithName("Platform.Audit.History")
            .WithSummary("The full change history of one record (module, entityType, entityId), for History tabs.")
            .Produces<ApiResponse<LogPage<AuditRow>>>();
    }

    private static void MapExports(IEndpointRouteBuilder api)
    {
        api.MapGet("/platform/logs/api/export", (DateTime? from, DateTime? to, string? user, string? endpoint, short? minStatus, short? maxStatus, int? minDurationMs, bool? failedOnly,
                ILogQueries queries, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                ExportAsync(queries, LogKind.Api, new ApiLogFilter(user, endpoint, minStatus, maxStatus, minDurationMs, failedOnly ?? false), from, to, http, ctx, ct))
            .RequirePermission("Platform.Logs.Read")
            .RequirePermission("Platform.Logs.Export")
            .WithTags("Logs and audit")
            .WithName("Platform.Logs.Api.Export")
            .WithSummary("API calls as CSV, at most 100,000 rows. The export is recorded as a security event.");

        api.MapGet("/platform/logs/database/export", (DateTime? from, DateTime? to, string? procedure, int? minDurationMs, bool? failedOnly,
                ILogQueries queries, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                ExportAsync(queries, LogKind.Database, new DbLogFilter(procedure, minDurationMs, failedOnly ?? false), from, to, http, ctx, ct))
            .RequirePermission("Platform.Logs.Read")
            .RequirePermission("Platform.Logs.Export")
            .WithTags("Logs and audit")
            .WithName("Platform.Logs.Database.Export")
            .WithSummary("Stored procedure calls as CSV, at most 100,000 rows.");

        api.MapGet("/platform/logs/security/export", (DateTime? from, DateTime? to, string? user, string? eventType, bool? failedOnly,
                ILogQueries queries, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                ExportAsync(queries, LogKind.Security, new SecurityEventFilter(user, eventType, failedOnly ?? false), from, to, http, ctx, ct))
            .RequirePermission("Platform.Logs.Read")
            .RequirePermission("Platform.Logs.Export")
            .WithTags("Logs and audit")
            .WithName("Platform.Logs.Security.Export")
            .WithSummary("Security events as CSV, at most 100,000 rows.");

        api.MapGet("/platform/audit/export", (DateTime? from, DateTime? to, string? user, string? module, string? entityType, string? entityId, string? action,
                ILogQueries queries, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                ExportAsync(queries, LogKind.Audit, new AuditFilter(user, module, entityType, entityId, action), from, to, http, ctx, ct))
            .RequirePermission("Platform.Audit.Read")
            .RequirePermission("Platform.Logs.Export")
            .WithTags("Logs and audit")
            .WithName("Platform.Audit.Export")
            .WithSummary("Business audit history as CSV, at most 100,000 rows.");
    }

    private static async Task<IResult> ExportAsync(ILogQueries queries, LogKind kind, object filter, DateTime? from, DateTime? to, HttpContext http, IRequestContext ctx, CancellationToken ct)
    {
        var export = queries.PrepareExport(kind, filter, new LogWindow(from, to, null, null));
        if (export.IsFailure)
        {
            return export.ToHttpResult(http, ctx);
        }

        http.Response.ContentType = "text/csv; charset=utf-8";
        http.Response.Headers.ContentDisposition = $"attachment; filename=\"{export.Value.FileName}\"";
        await using var writer = new StreamWriter(http.Response.Body, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true), bufferSize: 64 * 1024, leaveOpen: true);
        await queries.WriteExportAsync(export.Value, writer, ct);
        return Results.Empty;
    }
}

public sealed record ClientLogEntry(string? Level, string? Message, string? Url, string? Detail, DateTime? OccurredAt, string? CorrelationId);
