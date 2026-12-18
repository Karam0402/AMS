using Ams.Platform.Application.Organization;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Results;
using FluentValidation;

namespace Ams.Platform.Application.Currencies;

/// <summary>A currency of the currencies master (Core.Currency): its name, the symbol amounts are shown with, and decimals.</summary>
public sealed class CurrencyItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string Symbol { get; init; }
    public byte DecimalPlaces { get; init; }
    public int SortOrder { get; init; }
    public bool IsActive { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public byte[] RowVer { get; init; } = [];

    public string RowVersion => Ams.SharedKernel.Api.RowVersion.Encode(RowVer);
}

public sealed record SaveCurrencyRequest(string Name, string Symbol, byte DecimalPlaces, int SortOrder, bool IsActive, string? RowVersion);

public sealed record MyCurrency(string? CurrencyCode);

public sealed class SaveCurrencyRequestValidator : AbstractValidator<SaveCurrencyRequest>
{
    public SaveCurrencyRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100).WithErrorCode("INVALID_NAME");
        RuleFor(x => x.Symbol).NotEmpty().MaximumLength(10).WithErrorCode("INVALID_SYMBOL");
        RuleFor(x => x.DecimalPlaces).InclusiveBetween((byte)0, (byte)4).WithErrorCode("INVALID_DECIMALS");
        RuleFor(x => x.SortOrder).InclusiveBetween(0, 100000).WithErrorCode("INVALID_SORT_ORDER");
        RuleFor(x => x.RowVersion).MaximumLength(20).WithErrorCode("INVALID_ROW_VERSION");
    }
}

public interface ICurrencyRepository
{
    Task<IReadOnlyList<CurrencyItem>> ListAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<bool> SaveAsync(string code, SaveCurrencyRequest request, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    Task SetMyCurrencyAsync(string? currency, CancellationToken cancellationToken);
}

public interface ICurrencyService
{
    Task<Result<IReadOnlyList<CurrencyItem>>> ListAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<Result<Saved>> SaveAsync(string code, SaveCurrencyRequest request, CancellationToken cancellationToken);

    /// <summary>The signed-in user's own display currency; null or empty goes back to the organisation's. Amounts are not converted.</summary>
    Task<Result<MyCurrency>> SetMyCurrencyAsync(string? currency, CancellationToken cancellationToken);
}

internal sealed class CurrencyService(ICurrencyRepository repository) : ICurrencyService
{
    private static readonly Error InvalidCurrency = Error.Validation("INVALID_CURRENCY", "A currency code is three capital letters, such as INR.", "code");

    public async Task<Result<IReadOnlyList<CurrencyItem>>> ListAsync(bool includeInactive, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<CurrencyItem>>.Success(await repository.ListAsync(includeInactive, cancellationToken).ConfigureAwait(false));

    public async Task<Result<Saved>> SaveAsync(string code, SaveCurrencyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var normalized = (code ?? string.Empty).Trim().ToUpperInvariant();
        if (!IsCode(normalized))
        {
            return InvalidCurrency;
        }

        byte[]? expected = null;
        if (!string.IsNullOrEmpty(request.RowVersion))
        {
            if (!RowVersion.TryDecode(request.RowVersion, out var decoded))
            {
                return Error.Validation("INVALID_ROW_VERSION", "The row version is not valid. Reload and try again.", "rowVersion");
            }

            expected = decoded;
        }

        var clean = request with { Name = request.Name.Trim(), Symbol = request.Symbol.Trim() };
        var created = await repository.SaveAsync(normalized, clean, expected, cancellationToken).ConfigureAwait(false);
        return new Saved(normalized, created);
    }

    public async Task<Result<MyCurrency>> SetMyCurrencyAsync(string? currency, CancellationToken cancellationToken)
    {
        string? normalized = string.IsNullOrWhiteSpace(currency) ? null : currency.Trim().ToUpperInvariant();
        if (normalized is not null && !IsCode(normalized))
        {
            return InvalidCurrency;
        }

        await repository.SetMyCurrencyAsync(normalized, cancellationToken).ConfigureAwait(false);
        return new MyCurrency(normalized);
    }

    private static bool IsCode(string value) => value.Length == 3 && value.All(c => c is >= 'A' and <= 'Z');
}
