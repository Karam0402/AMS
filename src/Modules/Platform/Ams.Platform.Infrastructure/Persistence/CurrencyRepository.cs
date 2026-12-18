using Ams.Infrastructure.Data.Sql;
using Ams.Platform.Application.Currencies;

namespace Ams.Platform.Infrastructure.Persistence;

internal sealed class CurrencyRepository(IStoredProcedureExecutor sp) : ICurrencyRepository
{
    public Task<IReadOnlyList<CurrencyItem>> ListAsync(bool includeInactive, CancellationToken cancellationToken) =>
        sp.QueryAsync<CurrencyItem>(new SpCommand("Core.usp_Currency_List", new { IncludeInactive = includeInactive }) { SystemScope = true }, cancellationToken);

    public async Task<bool> SaveAsync(string code, SaveCurrencyRequest request, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<bool>(
            new SpCommand("Core.usp_Currency_Save", new
            {
                Code = code,
                request.Name,
                request.Symbol,
                request.DecimalPlaces,
                request.SortOrder,
                request.IsActive,
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken).ConfigureAwait(false);

    public Task SetMyCurrencyAsync(string? currency, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(new SpCommand("Security.usp_User_SetMyCurrency", new { CurrencyCode = currency }), cancellationToken);
}
