using Ams.SharedKernel.Api;

namespace Ams.Configuration.Application.Abstractions;

public interface IFormRepository
{
    Task<IReadOnlyList<FieldTypeInfo>> ListFieldTypesAsync(CancellationToken cancellationToken);

    Task<PagedList<FormSummary>> ListAsync(string? search, int page, int pageSize, CancellationToken cancellationToken);

    Task<FormDetails?> GetAsync(string formCode, CancellationToken cancellationToken);

    Task<FormVersionDefinition?> GetVersionAsync(string formCode, VersionSelector which, int? versionNo, CancellationToken cancellationToken);

    Task CreateAsync(string formCode, string name, string? description, string module, string definitionJson, CancellationToken cancellationToken);

    Task<DraftSaved> SaveDraftAsync(string formCode, string name, string? description, string module, string definitionJson, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    Task<PublishedVersion> PublishAsync(string formCode, byte[] expectedRowVersion, CancellationToken cancellationToken);
}

public interface ILookupRepository
{
    Task<IReadOnlyList<LookupListSummary>> ListAsync(CancellationToken cancellationToken);

    Task<LookupListDetails?> GetAsync(string listCode, CancellationToken cancellationToken);

    Task SaveAsync(string listCode, string name, bool isActive, string itemsJson, CancellationToken cancellationToken);
}

public interface IRecordRepository
{
    Task<PagedList<FormRecord>> ListAsync(string formCode, string? search, int page, int pageSize, CancellationToken cancellationToken);

    Task<FormRecord?> GetAsync(string formCode, Guid recordId, CancellationToken cancellationToken);

    Task<FormRecord> CreateAsync(string formCode, int formVersionNo, string dataJson, CancellationToken cancellationToken);

    Task<FormRecord> UpdateAsync(string formCode, Guid recordId, int formVersionNo, string dataJson, byte[] expectedRowVersion, CancellationToken cancellationToken);

    Task DeleteAsync(string formCode, Guid recordId, byte[] expectedRowVersion, CancellationToken cancellationToken);

    Task<IReadOnlyList<FormRecordChange>> HistoryAsync(string formCode, Guid recordId, CancellationToken cancellationToken);
}
