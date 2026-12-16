using Ams.SharedKernel.Results;

namespace Ams.SharedKernel.Documents;

/// <summary>The record a file is attached to: module, record type and the record's public key (tag, number, code).</summary>
public sealed record DocumentOwner(string Module, string Type, string Id);

public sealed class DocumentInfo
{
    public Guid PublicId { get; init; }
    public required string FileName { get; init; }
    public required string ContentType { get; init; }
    public long SizeBytes { get; init; }
    public required string Category { get; init; }
    public string? UploadedByName { get; init; }
    public DateTime UploadedAt { get; init; }
}

/// <summary>An open file for download. Dispose it when done.</summary>
public sealed record DocumentContent(string FileName, string ContentType, long SizeBytes, Stream Content) : IDisposable
{
    public void Dispose() => Content.Dispose();
}

/// <summary>
/// Stores files attached to business records. Callers check that the record exists and that the user may change it;
/// the store checks the file itself (size, type, content) and keeps it outside the web root.
/// </summary>
public interface IDocumentStore
{
    Task<IReadOnlyList<DocumentInfo>> ListAsync(DocumentOwner owner, CancellationToken cancellationToken);

    Task<Result<DocumentInfo>> SaveAsync(DocumentOwner owner, string fileName, string? contentType, string? category, Stream content, CancellationToken cancellationToken);

    Task<Result<DocumentContent>> OpenAsync(DocumentOwner owner, Guid documentId, CancellationToken cancellationToken);

    Task<Result> DeleteAsync(DocumentOwner owner, Guid documentId, CancellationToken cancellationToken);
}
