using System.Text.Json.Nodes;
using Ams.Configuration.Application.Abstractions;
using Ams.Infrastructure.Data.Sql;
using Ams.SharedKernel.Api;

namespace Ams.Configuration.Infrastructure.Persistence;

internal sealed class RecordRepository(IStoredProcedureExecutor sp) : IRecordRepository
{
    public Task<PagedList<FormRecord>> ListAsync(string formCode, string? search, int page, int pageSize, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Data.usp_FormRecord_List", new { FormCode = formCode, Search = search, PageNumber = page, PageSize = pageSize }),
            async grid =>
            {
                var items = (await grid.ReadAsync<RecordRow>().ConfigureAwait(false)).Select(ToRecord).ToList();
                var total = await grid.ReadSingleAsync<long>().ConfigureAwait(false);
                return new PagedList<FormRecord>(items, page, pageSize, total);
            },
            cancellationToken);

    public async Task<FormRecord?> GetAsync(string formCode, Guid recordId, CancellationToken cancellationToken)
    {
        var row = await sp.QuerySingleOrDefaultAsync<RecordRow>(
            new SpCommand("Data.usp_FormRecord_Get", new { FormCode = formCode, RecordId = recordId }),
            cancellationToken).ConfigureAwait(false);
        return row is null ? null : ToRecord(row);
    }

    public async Task<FormRecord> CreateAsync(string formCode, int formVersionNo, string dataJson, CancellationToken cancellationToken)
    {
        var row = await sp.QuerySingleOrDefaultAsync<RecordRow>(
            new SpCommand("Data.usp_FormRecord_Create", new { FormCode = formCode, FormVersionNo = formVersionNo, DataJson = dataJson }),
            cancellationToken).ConfigureAwait(false);
        return ToRecord(row!);
    }

    public async Task<FormRecord> UpdateAsync(string formCode, Guid recordId, int formVersionNo, string dataJson, byte[] expectedRowVersion, CancellationToken cancellationToken)
    {
        var row = await sp.QuerySingleOrDefaultAsync<RecordRow>(
            new SpCommand("Data.usp_FormRecord_Update", new
            {
                FormCode = formCode,
                RecordId = recordId,
                FormVersionNo = formVersionNo,
                DataJson = dataJson,
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken).ConfigureAwait(false);
        return ToRecord(row!);
    }

    public Task DeleteAsync(string formCode, Guid recordId, byte[] expectedRowVersion, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(
            new SpCommand("Data.usp_FormRecord_Delete", new { FormCode = formCode, RecordId = recordId, ExpectedRowVer = expectedRowVersion }),
            cancellationToken);

    public async Task<IReadOnlyList<FormRecordChange>> HistoryAsync(string formCode, Guid recordId, CancellationToken cancellationToken)
    {
        var rows = await sp.QueryAsync<HistoryRow>(
            new SpCommand("Data.usp_FormRecord_History", new { FormCode = formCode, RecordId = recordId }),
            cancellationToken).ConfigureAwait(false);
        return rows.Select(r => new FormRecordChange(
                r.ChangeType,
                r.FormVersionNo,
                Parse(r.OldDataJson),
                Parse(r.NewDataJson),
                r.ChangedBy,
                r.ChangedByName,
                r.ChangedAt,
                r.CorrelationId))
            .ToList();
    }

    private static JsonObject? Parse(string? json) => json is null ? null : JsonNode.Parse(json) as JsonObject;

    private static FormRecord ToRecord(RecordRow row) => new(
        row.Id,
        row.RecordNo,
        row.FormCode,
        row.FormVersionNo,
        Parse(row.DataJson) ?? [],
        row.CreatedAt,
        row.CreatedBy,
        row.CreatedByName,
        row.ModifiedAt,
        row.ModifiedBy,
        row.ModifiedByName,
        RowVersion.Encode(row.RowVer));

    private sealed class RecordRow
    {
        public Guid Id { get; init; }
        public string RecordNo { get; init; } = string.Empty;
        public string FormCode { get; init; } = string.Empty;
        public int FormVersionNo { get; init; }
        public string DataJson { get; init; } = "{}";
        public DateTime CreatedAt { get; init; }
        public long? CreatedBy { get; init; }
        public string? CreatedByName { get; init; }
        public DateTime? ModifiedAt { get; init; }
        public long? ModifiedBy { get; init; }
        public string? ModifiedByName { get; init; }
        public byte[] RowVer { get; init; } = [];
    }

    private sealed class HistoryRow
    {
        public string ChangeType { get; init; } = string.Empty;
        public int FormVersionNo { get; init; }
        public string? OldDataJson { get; init; }
        public string? NewDataJson { get; init; }
        public long? ChangedBy { get; init; }
        public string? ChangedByName { get; init; }
        public DateTime ChangedAt { get; init; }
        public string? CorrelationId { get; init; }
    }
}
