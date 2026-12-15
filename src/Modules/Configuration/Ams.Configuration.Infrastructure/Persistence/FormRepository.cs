using Ams.Configuration.Application.Abstractions;
using Ams.Configuration.Domain.Forms;
using Ams.Infrastructure.Data.Sql;
using Ams.SharedKernel.Api;

namespace Ams.Configuration.Infrastructure.Persistence;

internal sealed class FormRepository(IStoredProcedureExecutor sp) : IFormRepository
{
    public Task<IReadOnlyList<FieldTypeInfo>> ListFieldTypesAsync(CancellationToken cancellationToken) =>
        sp.QueryAsync<FieldTypeInfo>(new SpCommand("Configuration.usp_FieldType_List"), cancellationToken);

    public Task<PagedList<FormSummary>> ListAsync(string? search, int page, int pageSize, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Configuration.usp_Form_List", new { Search = search, PageNumber = page, PageSize = pageSize }),
            async grid =>
            {
                var items = (await grid.ReadAsync<FormSummary>().ConfigureAwait(false)).ToList();
                var total = await grid.ReadSingleAsync<long>().ConfigureAwait(false);
                return new PagedList<FormSummary>(items, page, pageSize, total);
            },
            cancellationToken);

    public Task<FormDetails?> GetAsync(string formCode, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Configuration.usp_Form_Get", new { FormCode = formCode }),
            async grid =>
            {
                var form = await grid.ReadSingleOrDefaultAsync<FormSummary>().ConfigureAwait(false);
                var versions = (await grid.ReadAsync<FormVersionSummary>().ConfigureAwait(false)).ToList();
                return form is null ? null : new FormDetails(form, versions);
            },
            cancellationToken);

    public async Task<FormVersionDefinition?> GetVersionAsync(string formCode, VersionSelector which, int? versionNo, CancellationToken cancellationToken)
    {
        var row = await sp.QuerySingleOrDefaultAsync<VersionRow>(
            new SpCommand("Configuration.usp_FormVersion_Get", new
            {
                FormCode = formCode,
                Which = which switch { VersionSelector.Draft => "draft", VersionSelector.Number => "number", _ => "published" },
                VersionNo = versionNo,
            }),
            cancellationToken).ConfigureAwait(false);

        return row is null ? null : new FormVersionDefinition(
            row.FormCode,
            row.FormName,
            row.FormDescription,
            row.Module,
            row.VersionNo,
            row.Status,
            FormDefinition.Parse(row.DefinitionJson),
            RowVersion.Encode(row.RowVer),
            row.PublishedAt);
    }

    public Task CreateAsync(string formCode, string name, string? description, string module, string definitionJson, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(
            new SpCommand("Configuration.usp_Form_Create", new { FormCode = formCode, Name = name, Description = description, Module = module, DefinitionJson = definitionJson }),
            cancellationToken);

    public async Task<DraftSaved> SaveDraftAsync(string formCode, string name, string? description, string module, string definitionJson, byte[]? expectedRowVersion, CancellationToken cancellationToken)
    {
        var row = await sp.QuerySingleOrDefaultAsync<SavedRow>(
            new SpCommand("Configuration.usp_Form_SaveDraft", new
            {
                FormCode = formCode,
                Name = name,
                Description = description,
                Module = module,
                DefinitionJson = definitionJson,
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken).ConfigureAwait(false);
        return new DraftSaved(row!.VersionNo, RowVersion.Encode(row.RowVer));
    }

    public async Task<PublishedVersion> PublishAsync(string formCode, byte[] expectedRowVersion, CancellationToken cancellationToken)
    {
        var row = await sp.QuerySingleOrDefaultAsync<PublishedRow>(
            new SpCommand("Configuration.usp_Form_Publish", new { FormCode = formCode, ExpectedRowVer = expectedRowVersion }),
            cancellationToken).ConfigureAwait(false);
        return new PublishedVersion(row!.VersionNo, row.PublishedAt);
    }

    private sealed class VersionRow
    {
        public string FormCode { get; init; } = string.Empty;
        public string FormName { get; init; } = string.Empty;
        public string? FormDescription { get; init; }
        public string Module { get; init; } = string.Empty;
        public int VersionNo { get; init; }
        public string Status { get; init; } = string.Empty;
        public string DefinitionJson { get; init; } = "{}";
        public byte[] RowVer { get; init; } = [];
        public DateTime? PublishedAt { get; init; }
    }

    private sealed class SavedRow
    {
        public int VersionNo { get; init; }
        public byte[] RowVer { get; init; } = [];
    }

    private sealed class PublishedRow
    {
        public int VersionNo { get; init; }
        public DateTime PublishedAt { get; init; }
    }
}
