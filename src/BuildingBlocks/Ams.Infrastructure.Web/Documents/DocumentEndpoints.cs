using Ams.Infrastructure.Web.Security;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Documents;
using Ams.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Ams.Infrastructure.Web.Documents;

/// <summary>
/// Adds attachment endpoints under a record route, e.g. /asset/assets/{ownerId}/documents. The module supplies
/// its permissions and a check that the record exists, so a file can never be attached to a record you cannot see.
/// </summary>
public static class DocumentEndpoints
{
    public delegate Task<bool> OwnerExists(string ownerId, HttpContext http, CancellationToken cancellationToken);

    public static void MapDocumentEndpoints(this RouteGroupBuilder group, string module, string ownerType, string readPermission, string managePermission, OwnerExists ownerExists, string tag)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(ownerExists);
        var prefix = $"{module}.{ownerType}.Documents";

        group.MapGet("/{ownerId}/documents", async (string ownerId, IDocumentStore store, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
            {
                if (!await ownerExists(ownerId, http, ct))
                {
                    return NotFound(ownerType).ToHttpResult(http, ctx);
                }

                return Result<IReadOnlyList<DocumentInfo>>.Success(await store.ListAsync(new DocumentOwner(module, ownerType, ownerId), ct)).ToHttpResult(http, ctx);
            })
            .RequirePermission(readPermission)
            .WithTags(tag)
            .WithName(prefix + ".List")
            .WithSummary($"Files attached to a {ownerType.ToLowerInvariant()}.")
            .Produces<ApiResponse<IReadOnlyList<DocumentInfo>>>();

        group.MapPost("/{ownerId}/documents", async (string ownerId, IFormFile file, [Microsoft.AspNetCore.Mvc.FromForm] string? category, IDocumentStore store, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
            {
                if (!await ownerExists(ownerId, http, ct))
                {
                    return NotFound(ownerType).ToHttpResult(http, ctx);
                }

                await using var stream = file.OpenReadStream();
                return (await store.SaveAsync(new DocumentOwner(module, ownerType, ownerId), file.FileName, file.ContentType, category, stream, ct)).ToHttpResult(http, ctx);
            })
            .RequirePermission(managePermission)
            .DisableAntiforgery()
            .WithTags(tag)
            .WithName(prefix + ".Upload")
            .WithSummary("Attach a file (multipart field 'file', optional 'category'). PDF, images, Office files, text and CSV up to 20 MB.")
            .Produces<ApiResponse<DocumentInfo>>();

        group.MapGet("/{ownerId}/documents/{documentId:guid}", async (string ownerId, Guid documentId, IDocumentStore store, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
            {
                var opened = await store.OpenAsync(new DocumentOwner(module, ownerType, ownerId), documentId, ct);
                if (opened.IsFailure)
                {
                    return opened.ToHttpResult(http, ctx);
                }

                // Images and PDFs open in the browser; everything else downloads. nosniff stops content-type guessing.
                var doc = opened.Value;
                http.Response.Headers.XContentTypeOptions = "nosniff";
                http.Response.Headers.ContentSecurityPolicy = "default-src 'none'; img-src 'self'; style-src 'unsafe-inline'; sandbox";
                var inline = doc.ContentType.StartsWith("image/", StringComparison.Ordinal) || doc.ContentType == "application/pdf";
                return Results.File(doc.Content, doc.ContentType, inline ? null : doc.FileName, enableRangeProcessing: true);
            })
            .RequirePermission(readPermission)
            .WithTags(tag)
            .WithName(prefix + ".Download")
            .WithSummary("Download an attached file.");

        group.MapDelete("/{ownerId}/documents/{documentId:guid}", async (string ownerId, Guid documentId, IDocumentStore store, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await store.DeleteAsync(new DocumentOwner(module, ownerType, ownerId), documentId, ct)).ToHttpResult(http, ctx))
            .RequirePermission(managePermission)
            .WithTags(tag)
            .WithName(prefix + ".Delete")
            .WithSummary("Remove an attached file. The file is kept in storage for audit.");
    }

    private static Result NotFound(string ownerType) =>
        Result.Failure(Error.NotFound($"{ownerType.ToUpperInvariant()}_NOT_FOUND", $"The {ownerType.ToLowerInvariant()} does not exist."));
}
