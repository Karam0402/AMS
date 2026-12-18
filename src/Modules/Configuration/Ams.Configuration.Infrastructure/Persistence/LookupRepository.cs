using System.Text.Json;
using Ams.Configuration.Application.Abstractions;
using Ams.Infrastructure.Data.Sql;

namespace Ams.Configuration.Infrastructure.Persistence;

internal sealed class LookupRepository(IStoredProcedureExecutor sp) : ILookupRepository
{
    public Task<IReadOnlyList<LookupListSummary>> ListAsync(CancellationToken cancellationToken) =>
        sp.QueryAsync<LookupListSummary>(new SpCommand("Configuration.usp_LookupList_List"), cancellationToken);

    public Task<LookupListDetails?> GetAsync(string listCode, LookupQuery query, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Configuration.usp_LookupList_Get", new
            {
                ListCode = listCode,
                Search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim(),
                CodesJson = query.Codes is null ? null : JsonSerializer.Serialize(query.Codes),
                query.Top,
            }),
            async grid =>
            {
                var list = await grid.ReadSingleOrDefaultAsync<ListRow>().ConfigureAwait(false);
                var items = (await grid.ReadAsync<LookupItem>().ConfigureAwait(false)).ToList();
                return list is null ? null : new LookupListDetails(list.Code, list.Name, list.IsActive, items, list.IsSystem, list.ServerSearch);
            },
            cancellationToken);

    public Task SaveAsync(string listCode, string name, bool isActive, string itemsJson, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(
            new SpCommand("Configuration.usp_LookupList_Save", new { ListCode = listCode, Name = name, IsActive = isActive, ItemsJson = itemsJson }),
            cancellationToken);

    private sealed class ListRow
    {
        public string Code { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public bool IsActive { get; init; }

        public bool IsSystem { get; init; }

        public bool ServerSearch { get; init; }
    }
}
