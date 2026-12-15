using System.Data;
using Ams.Configuration.Application.Abstractions;
using Ams.Configuration.Domain.Endpoints;
using Ams.Infrastructure.Data.Sql;
using Ams.SharedKernel.Api;
using Dapper;

namespace Ams.Configuration.Infrastructure.Persistence;

/// <summary>
/// Calls an approved procedure through the standard executor, so tenant context, the injected parameters,
/// error translation and the database execution log all apply exactly as for built-in endpoints.
/// </summary>
internal sealed class DynamicProcedureRunner(IStoredProcedureExecutor sp) : IDynamicProcedureRunner
{
    /// <summary>Largest number of rows a List endpoint returns; larger results should use a Paged procedure.</summary>
    public const int MaxListRows = 1000;

    public async Task<DynamicResult> RunAsync(string procedureName, string resultShape, IReadOnlyList<BoundParameter> parameters, CancellationToken cancellationToken)
    {
        var values = new DynamicParameters();
        foreach (var p in parameters)
        {
            var (type, size) = p.SqlType switch
            {
                "int" => (DbType.Int32, (int?)null),
                "bigint" => (DbType.Int64, null),
                "decimal" => (DbType.Decimal, null),
                "nvarchar" => (DbType.String, p.MaxLength ?? -1),
                "bit" => (DbType.Boolean, null),
                "date" => (DbType.Date, null),
                "datetime2" => (DbType.DateTime2, null),
                "uniqueidentifier" => (DbType.Guid, null),
                _ => throw new InvalidOperationException($"Unsupported SQL type '{p.SqlType}'."),
            };
            values.Add(p.Name, p.Value, type, size: size, precision: p.Precision, scale: p.Scale);
        }

        var command = new SpCommand(procedureName, values);
        switch (resultShape)
        {
            case ResultShapes.Single:
                var row = await sp.QuerySingleOrDefaultAsync<dynamic>(command, cancellationToken).ConfigureAwait(false);
                return row is null ? new DynamicResult(null, null, Found: false) : new DynamicResult(ToDictionary(row), null);

            case ResultShapes.List:
                var rows = await sp.QueryAsync<dynamic>(command, cancellationToken).ConfigureAwait(false);
                return new DynamicResult(rows.Take(MaxListRows).Select(r => ToDictionary(r)).ToList(), null);

            case ResultShapes.Paged:
                return await sp.QueryMultipleAsync(
                    command,
                    async grid =>
                    {
                        var items = (await grid.ReadAsync().ConfigureAwait(false)).Select(r => ToDictionary(r)).ToList();
                        var total = await grid.ReadSingleAsync<long>().ConfigureAwait(false);
                        var page = parameters.FirstOrDefault(p => p.Name.Equals("PageNumber", StringComparison.OrdinalIgnoreCase))?.Value as int? ?? 1;
                        var size = parameters.FirstOrDefault(p => p.Name.Equals("PageSize", StringComparison.OrdinalIgnoreCase))?.Value as int? ?? items.Count;
                        return new DynamicResult(items, new PageInfo(page, size, total));
                    },
                    cancellationToken).ConfigureAwait(false);

            default:
                var affected = await sp.ExecuteAsync(command, cancellationToken).ConfigureAwait(false);
                return new DynamicResult(new { rowsAffected = affected }, null);
        }
    }

    private static Dictionary<string, object?> ToDictionary(object row) =>
        ((IDictionary<string, object>)row).ToDictionary(kv => kv.Key, kv => (object?)kv.Value, StringComparer.Ordinal);
}
