using Ams.Infrastructure.Data.Sql;
using Ams.Reporting.Application;

namespace Ams.Reporting.Infrastructure;

internal sealed class ReportRepository(IStoredProcedureExecutor sp) : IReportRepository
{
    public async Task<IReadOnlyList<IDictionary<string, object?>>> RunAsync(string procedure, IReadOnlyDictionary<string, object?> parameters, int maxRows, CancellationToken cancellationToken)
    {
        var args = new Dictionary<string, object?>(parameters, StringComparer.Ordinal) { ["MaxRows"] = maxRows };

        // Dapper returns untyped rows as dictionaries keyed by column name.
        var rows = await sp.QueryAsync<object>(new SpCommand(procedure, args) { TimeoutSeconds = 120 }, cancellationToken).ConfigureAwait(false);
        return rows.Select(r => (IDictionary<string, object?>)r).ToList();
    }

    public async Task<ReportHeader> HeaderAsync(CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<ReportHeader>(new SpCommand("Reporting.usp_ReportHeader"), cancellationToken).ConfigureAwait(false)
        ?? new ReportHeader("", null);

    public Task<Overview> OverviewAsync(CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand("Reporting.usp_Overview") { TimeoutSeconds = 60 },
            async grid => new Overview
            {
                Totals = await grid.ReadSingleAsync<OverviewTotals>().ConfigureAwait(false),
                ByStatus = (await grid.ReadAsync<StatusCount>().ConfigureAwait(false)).ToList(),
                ByCategory = (await grid.ReadAsync<CategoryCount>().ConfigureAwait(false)).ToList(),
                Months = (await grid.ReadAsync<OverviewMonth>().ConfigureAwait(false)).ToList(),
            },
            cancellationToken);
}
