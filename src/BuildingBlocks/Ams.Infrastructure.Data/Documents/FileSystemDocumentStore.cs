using System.Security.Cryptography;
using Ams.Infrastructure.Data.Sql;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Documents;
using Ams.SharedKernel.Results;
using Microsoft.Extensions.Options;

namespace Ams.Infrastructure.Data.Documents;

public sealed class DocumentOptions
{
    public const string SectionName = "Documents";

    /// <summary>Folder for uploaded files. Relative paths are under the application's content root. Keep it outside wwwroot.</summary>
    public string RootPath { get; set; } = "App_Data/documents";

    public long MaxFileBytes { get; set; } = 20 * 1024 * 1024;
}

/// <summary>
/// Keeps files on disk as {tenant}/{yyyy}/{MM}/{random}.bin with metadata in Core.Document. File names from the
/// browser are never used as paths. Only common office, PDF, image and text types are accepted, and images and
/// PDFs must start with the right signature, so a renamed executable is refused.
/// </summary>
public sealed class FileSystemDocumentStore(IStoredProcedureExecutor sp, IRequestContext requestContext, IOptions<DocumentOptions> options, Microsoft.Extensions.Hosting.IHostEnvironment environment) : IDocumentStore
{
    private static readonly Dictionary<string, string> AllowedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".gif"] = "image/gif",
        [".webp"] = "image/webp",
        [".txt"] = "text/plain",
        [".csv"] = "text/csv",
        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        [".pptx"] = "application/vnd.openxmlformats-officedocument.presentationml.presentation",
    };

    private static readonly string[] Categories = ["Document", "Image", "Invoice", "Warranty", "Evidence", "Other"];

    public async Task<IReadOnlyList<DocumentInfo>> ListAsync(DocumentOwner owner, CancellationToken cancellationToken) =>
        await sp.QueryAsync<DocumentInfo>(new SpCommand("Core.usp_Document_List", new { OwnerModule = owner.Module, OwnerType = owner.Type, OwnerId = owner.Id }), cancellationToken).ConfigureAwait(false);

    public async Task<Result<DocumentInfo>> SaveAsync(DocumentOwner owner, string fileName, string? contentType, string? category, Stream content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(content);
        var name = CleanFileName(fileName);
        var extension = Path.GetExtension(name);
        if (string.IsNullOrEmpty(extension) || !AllowedTypes.TryGetValue(extension, out var type))
        {
            return Error.Validation("FILE_TYPE_NOT_ALLOWED", $"Allowed files: {string.Join(", ", AllowedTypes.Keys)}.", "file");
        }

        var chosenCategory = category is null ? (type.StartsWith("image/", StringComparison.Ordinal) ? "Image" : "Document") : Categories.FirstOrDefault(c => c.Equals(category, StringComparison.OrdinalIgnoreCase));
        if (chosenCategory is null)
        {
            return Error.Validation("INVALID_CATEGORY", $"Category must be one of: {string.Join(", ", Categories)}.", "category");
        }

        var tenantId = requestContext.TenantId ?? throw new InvalidOperationException("A tenant is required to store documents.");
        var now = DateTime.UtcNow;
        var key = Path.Combine(tenantId.ToString(System.Globalization.CultureInfo.InvariantCulture), now.ToString("yyyy", System.Globalization.CultureInfo.InvariantCulture), now.ToString("MM", System.Globalization.CultureInfo.InvariantCulture), Guid.NewGuid().ToString("N") + ".bin");
        var path = FullPath(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        long size;
        string hash;
        var header = new byte[16];
        var headerLength = 0;
        try
        {
            await using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            using (var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var buffer = new byte[81920];
                size = 0;
                int read;
                while ((read = await content.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    if (headerLength < header.Length)
                    {
                        var take = Math.Min(read, header.Length - headerLength);
                        Array.Copy(buffer, 0, header, headerLength, take);
                        headerLength += take;
                    }

                    size += read;
                    if (size > options.Value.MaxFileBytes)
                    {
                        break;
                    }

                    sha.AppendData(buffer, 0, read);
                    await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                }

                hash = Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
            }

            if (size == 0 || size > options.Value.MaxFileBytes)
            {
                File.Delete(path);
                return Error.Validation("INVALID_FILE_SIZE", $"Files must be between 1 byte and {options.Value.MaxFileBytes / (1024 * 1024)} MB.", "file");
            }

            if (!SignatureMatches(type, header.AsSpan(0, headerLength)))
            {
                File.Delete(path);
                return Error.Validation("FILE_CONTENT_MISMATCH", "The file's content does not match its extension.", "file");
            }

            var publicId = await sp.QuerySingleOrDefaultAsync<Guid>(
                new SpCommand("Core.usp_Document_Create", new
                {
                    OwnerModule = owner.Module,
                    OwnerType = owner.Type,
                    OwnerId = owner.Id,
                    FileName = name,
                    ContentType = type,
                    SizeBytes = size,
                    Sha256 = hash,
                    StorageKey = key.Replace('\\', '/'),
                    Category = chosenCategory,
                }),
                cancellationToken).ConfigureAwait(false);

            return new DocumentInfo { PublicId = publicId, FileName = name, ContentType = type, SizeBytes = size, Category = chosenCategory, UploadedByName = requestContext.UserName, UploadedAt = now };
        }
        catch
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            throw;
        }
    }

    public async Task<Result<DocumentContent>> OpenAsync(DocumentOwner owner, Guid documentId, CancellationToken cancellationToken)
    {
        var row = await sp.QuerySingleOrDefaultAsync<StoredRow>(
            new SpCommand("Core.usp_Document_Get", new { DocumentPublicId = documentId, OwnerModule = owner.Module, OwnerType = owner.Type, OwnerId = owner.Id }),
            cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            return Error.NotFound("DOCUMENT_NOT_FOUND", "The document does not exist.");
        }

        var path = FullPath(row.StorageKey);
        if (!File.Exists(path))
        {
            return Error.NotFound("DOCUMENT_FILE_MISSING", "The document's file is missing from storage. Contact your administrator.");
        }

        return new DocumentContent(row.FileName, row.ContentType, row.SizeBytes, new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true));
    }

    public async Task<Result> DeleteAsync(DocumentOwner owner, Guid documentId, CancellationToken cancellationToken)
    {
        await sp.ExecuteAsync(
            new SpCommand("Core.usp_Document_Delete", new { DocumentPublicId = documentId, OwnerModule = owner.Module, OwnerType = owner.Type, OwnerId = owner.Id }),
            cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>Keeps only the last path segment and safe characters; never used as a path on disk.</summary>
    public static string CleanFileName(string? fileName)
    {
        var name = Path.GetFileName((fileName ?? string.Empty).Replace('\\', '/').Split('/')[^1]).Trim();
        var safe = new string(name.Where(c => !char.IsControl(c) && c is not ('"' or '<' or '>' or '|' or ':' or '*' or '?')).ToArray());
        if (safe.Length > 200)
        {
            var ext = Path.GetExtension(safe);
            safe = safe[..(200 - ext.Length)] + ext;
        }

        return string.IsNullOrWhiteSpace(safe) ? "file" : safe;
    }

    /// <summary>Checks the first bytes of images, PDFs and Office (zip) files.</summary>
    public static bool SignatureMatches(string contentType, ReadOnlySpan<byte> header) => contentType switch
    {
        "application/pdf" => header.StartsWith("%PDF"u8),
        "image/png" => header.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47 }),
        "image/jpeg" => header.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }),
        "image/gif" => header.StartsWith("GIF8"u8),
        "image/webp" => header.Length >= 12 && header.StartsWith("RIFF"u8) && header[8..12].SequenceEqual("WEBP"u8),
        _ when contentType.StartsWith("application/vnd.openxmlformats", StringComparison.Ordinal) => header.StartsWith(new byte[] { 0x50, 0x4B, 0x03, 0x04 }),
        _ => !header.Contains((byte)0),
    };

    private string FullPath(string key)
    {
        var root = Path.IsPathRooted(options.Value.RootPath) ? options.Value.RootPath : Path.Combine(environment.ContentRootPath, options.Value.RootPath);
        var full = Path.GetFullPath(Path.Combine(root, key.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(Path.GetFullPath(root), StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Document path escapes the storage root.");
        }

        return full;
    }

    private sealed class StoredRow
    {
        public Guid PublicId { get; init; }
        public required string FileName { get; init; }
        public required string ContentType { get; init; }
        public long SizeBytes { get; init; }
        public required string StorageKey { get; init; }
    }
}
