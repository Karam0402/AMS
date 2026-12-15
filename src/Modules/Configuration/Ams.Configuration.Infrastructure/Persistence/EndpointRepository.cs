using Ams.Configuration.Application.Abstractions;
using Ams.Configuration.Domain.Endpoints;
using Ams.Infrastructure.Data.Sql;
using Ams.SharedKernel.Api;

namespace Ams.Configuration.Infrastructure.Persistence;

internal sealed class EndpointRepository(IStoredProcedureExecutor sp) : IEndpointRepository
{
    public Task<IReadOnlyList<ApprovedProcedure>> ListApprovedProceduresAsync(CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync<IReadOnlyList<ApprovedProcedure>>(
            new SpCommand("Configuration.usp_ApprovedProcedure_List") { SystemScope = true },
            async grid =>
            {
                var procedures = (await grid.ReadAsync<ProcedureRow>().ConfigureAwait(false)).ToList();
                var parameters = (await grid.ReadAsync<ParameterRow>().ConfigureAwait(false)).ToLookup(p => p.ApprovedProcedureId);
                return procedures
                    .Select(p => new ApprovedProcedure(
                        p.Name,
                        p.Description,
                        p.Kind,
                        p.ResultShape,
                        p.IsAvailable,
                        parameters[p.ApprovedProcedureId].Select(r => new ApprovedParameter
                        {
                            Name = r.Name,
                            SqlType = r.SqlType,
                            MaxLength = r.MaxLength,
                            Precision = r.Precision,
                            Scale = r.Scale,
                            IsRequired = r.IsRequired,
                        }).ToList()))
                    .ToList();
            },
            cancellationToken);

    public Task<IReadOnlyList<EndpointSummary>> ListAsync(CancellationToken cancellationToken) =>
        sp.QueryAsync<EndpointSummary>(new SpCommand("Configuration.usp_ApiEndpoint_List"), cancellationToken);

    public Task<EndpointDetails?> GetAsync(string endpointCode, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Configuration.usp_ApiEndpoint_Get", new { EndpointCode = endpointCode }),
            async grid =>
            {
                var endpoint = await grid.ReadSingleOrDefaultAsync<EndpointSummary>().ConfigureAwait(false);
                var versions = (await grid.ReadAsync<VersionSummary>().ConfigureAwait(false)).ToList();
                return endpoint is null ? null : new EndpointDetails(endpoint, versions);
            },
            cancellationToken);

    public async Task<EndpointVersionDefinition?> GetVersionAsync(string endpointCode, VersionSelector which, int? versionNo, CancellationToken cancellationToken)
    {
        var row = await sp.QuerySingleOrDefaultAsync<VersionRow>(
            new SpCommand("Configuration.usp_ApiEndpointVersion_Get", new
            {
                EndpointCode = endpointCode,
                Which = which switch { VersionSelector.Draft => "draft", VersionSelector.Number => "number", _ => "published" },
                VersionNo = versionNo,
            }),
            cancellationToken).ConfigureAwait(false);

        return row is null ? null : new EndpointVersionDefinition(
            row.EndpointCode,
            row.Name,
            row.Description,
            row.IsActive,
            row.VersionNo,
            row.Status,
            EndpointDefinition.Parse(row.DefinitionJson),
            RowVersion.Encode(row.RowVer),
            row.PublishedAt);
    }

    public Task CreateAsync(string endpointCode, string name, string? description, string definitionJson, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(
            new SpCommand("Configuration.usp_ApiEndpoint_Create", new { EndpointCode = endpointCode, Name = name, Description = description, DefinitionJson = definitionJson }),
            cancellationToken);

    public async Task<DraftSaved> SaveDraftAsync(string endpointCode, string name, string? description, bool isActive, string definitionJson, byte[]? expectedRowVersion, CancellationToken cancellationToken)
    {
        var row = await sp.QuerySingleOrDefaultAsync<SavedRow>(
            new SpCommand("Configuration.usp_ApiEndpoint_SaveDraft", new
            {
                EndpointCode = endpointCode,
                Name = name,
                Description = description,
                IsActive = isActive,
                DefinitionJson = definitionJson,
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken).ConfigureAwait(false);
        return new DraftSaved(row!.VersionNo, RowVersion.Encode(row.RowVer));
    }

    public async Task<PublishedVersion> PublishAsync(string endpointCode, byte[] expectedRowVersion, CancellationToken cancellationToken)
    {
        var row = await sp.QuerySingleOrDefaultAsync<PublishedRow>(
            new SpCommand("Configuration.usp_ApiEndpoint_Publish", new { EndpointCode = endpointCode, ExpectedRowVer = expectedRowVersion }),
            cancellationToken).ConfigureAwait(false);
        return new PublishedVersion(row!.VersionNo, row.PublishedAt);
    }

    private sealed class ProcedureRow
    {
        public int ApprovedProcedureId { get; init; }
        public string Name { get; init; } = string.Empty;
        public string Description { get; init; } = string.Empty;
        public string Kind { get; init; } = string.Empty;
        public string ResultShape { get; init; } = string.Empty;
        public bool IsAvailable { get; init; }
    }

    private sealed class ParameterRow
    {
        public int ApprovedProcedureId { get; init; }
        public string Name { get; init; } = string.Empty;
        public string SqlType { get; init; } = string.Empty;
        public int? MaxLength { get; init; }
        public byte? Precision { get; init; }
        public byte? Scale { get; init; }
        public bool IsRequired { get; init; }
    }

    private sealed class VersionRow
    {
        public string EndpointCode { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public string? Description { get; init; }
        public bool IsActive { get; init; }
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
