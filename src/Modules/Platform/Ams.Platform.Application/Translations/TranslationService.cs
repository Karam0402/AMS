using System.Text.Json;
using Ams.Platform.Application.Organization;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Results;

namespace Ams.Platform.Application.Translations;

public interface ITranslationRepository
{
    Task<IReadOnlyList<LanguageItem>> ListLanguagesAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<bool> SaveLanguageAsync(string code, SaveLanguageRequest request, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    /// <summary>The merged text: the organisation's when <paramref name="forTenant"/>, otherwise the global text only.</summary>
    Task<TranslationBundle> BundleAsync(string language, bool forTenant, bool versionOnly, CancellationToken cancellationToken);

    Task<IReadOnlyList<TranslationRow>> ListAsync(TranslationScope scope, TranslationQuery query, CancellationToken cancellationToken);

    Task<TranslationSaveResult> SaveAsync(TranslationScope scope, string language, string itemsJson, string source, CancellationToken cancellationToken);

    Task SetMyLanguageAsync(string? language, CancellationToken cancellationToken);
}

/// <summary>Reads and writes the Translation Manager's spreadsheet (Key, English, the language's text).</summary>
public interface ITranslationSpreadsheet
{
    byte[] Write(string language, string languageName, TranslationScope scope, IReadOnlyList<TranslationRow> rows);

    /// <summary>The Key and text columns of the first sheet, or an error when the file is not a translation sheet.</summary>
    Result<IReadOnlyList<TranslationItem>> Read(Stream content);
}

public interface ITranslationService
{
    Task<Result<IReadOnlyList<LanguageItem>>> ListLanguagesAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<Result<Saved>> SaveLanguageAsync(string code, SaveLanguageRequest request, CancellationToken cancellationToken);

    Task<Result<TranslationBundle>> BundleAsync(string language, bool versionOnly, CancellationToken cancellationToken);

    Task<Result<TranslationPage>> ListAsync(TranslationScope scope, TranslationQuery query, CancellationToken cancellationToken);

    Task<Result<TranslationSaveResult>> SaveAsync(TranslationScope scope, string language, SaveTranslationsRequest request, CancellationToken cancellationToken);

    Task<Result<TranslationFile>> ExportAsync(TranslationScope scope, string language, bool missingOnly, CancellationToken cancellationToken);

    Task<Result<TranslationSaveResult>> ImportAsync(TranslationScope scope, string language, Stream content, CancellationToken cancellationToken);

    /// <summary>The signed-in user's own language; null or empty goes back to the organisation's.</summary>
    Task<Result<MyLanguage>> SetMyLanguageAsync(string? language, CancellationToken cancellationToken);
}

internal sealed class TranslationService(ITranslationRepository repository, ITranslationSpreadsheet spreadsheet, IRequestContext context) : ITranslationService
{
    private static readonly Error InvalidLanguage = Error.Validation("INVALID_LANGUAGE", "A language code is two small letters, optionally with a country, such as hi or pt-BR.", "code");

    public async Task<Result<IReadOnlyList<LanguageItem>>> ListLanguagesAsync(bool includeInactive, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<LanguageItem>>.Success(await repository.ListLanguagesAsync(includeInactive, cancellationToken).ConfigureAwait(false));

    public async Task<Result<Saved>> SaveLanguageAsync(string code, SaveLanguageRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var normalized = Normalize(code);
        if (!TranslationKeys.IsLanguage(normalized))
        {
            return InvalidLanguage;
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

        var clean = request with { Name = request.Name.Trim(), NativeName = request.NativeName.Trim() };
        var created = await repository.SaveLanguageAsync(normalized, clean, expected, cancellationToken).ConfigureAwait(false);
        return new Saved(normalized, created);
    }

    public async Task<Result<TranslationBundle>> BundleAsync(string language, bool versionOnly, CancellationToken cancellationToken)
    {
        var normalized = Normalize(language);
        if (!TranslationKeys.IsLanguage(normalized))
        {
            return InvalidLanguage;
        }

        return await repository.BundleAsync(normalized, context.TenantId is not null, versionOnly, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<TranslationPage>> ListAsync(TranslationScope scope, TranslationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var normalized = Normalize(query.Language);
        if (!TranslationKeys.IsLanguage(normalized))
        {
            return InvalidLanguage;
        }

        var clean = query with
        {
            Language = normalized,
            Search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim(),
            Prefix = string.IsNullOrWhiteSpace(query.Prefix) ? null : query.Prefix.Trim(),
            Offset = Math.Max(0, query.Offset),
            Limit = Math.Clamp(query.Limit, 1, 500),
        };
        var rows = await repository.ListAsync(scope, clean, cancellationToken).ConfigureAwait(false);
        return new TranslationPage(rows, rows.Count > 0 ? rows[0].TotalCount : 0);
    }

    public async Task<Result<TranslationSaveResult>> SaveAsync(TranslationScope scope, string language, SaveTranslationsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var normalized = Normalize(language);
        if (!TranslationKeys.IsLanguage(normalized))
        {
            return InvalidLanguage;
        }

        return await repository.SaveAsync(scope, normalized, Json(request.Items), "Screen", cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<TranslationFile>> ExportAsync(TranslationScope scope, string language, bool missingOnly, CancellationToken cancellationToken)
    {
        var normalized = Normalize(language);
        if (!TranslationKeys.IsLanguage(normalized))
        {
            return InvalidLanguage;
        }

        var languages = await repository.ListLanguagesAsync(true, cancellationToken).ConfigureAwait(false);
        var match = languages.FirstOrDefault(l => l.Code == normalized);
        if (match is null)
        {
            return Error.NotFound("UNKNOWN_LANGUAGE", "The language does not exist.");
        }

        var rows = await repository.ListAsync(scope, new TranslationQuery(normalized, null, null, missingOnly, 0, 50000), cancellationToken).ConfigureAwait(false);
        var content = spreadsheet.Write(normalized, match.Name, scope, rows);
        var who = scope == TranslationScope.Global ? "global" : "organisation";
        return new TranslationFile(content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"translations-{normalized}-{who}-{DateTime.UtcNow:yyyyMMdd}.xlsx");
    }

    public async Task<Result<TranslationSaveResult>> ImportAsync(TranslationScope scope, string language, Stream content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var normalized = Normalize(language);
        if (!TranslationKeys.IsLanguage(normalized))
        {
            return InvalidLanguage;
        }

        var read = spreadsheet.Read(content);
        if (!read.IsSuccess)
        {
            return read.FirstError;
        }

        // A blank cell in the sheet means "not translated yet", not "remove": an import never deletes text.
        var items = read.Value.Where(i => !string.IsNullOrWhiteSpace(i.Text)).ToList();
        var bad = items.FirstOrDefault(i => !TranslationKeys.IsKey(i.Key));
        if (bad is not null)
        {
            return Error.Validation("INVALID_KEY", $"The key '{bad.Key}' is not valid: use letters, digits, dots, dashes and underscores only.");
        }

        if (items.Count == 0)
        {
            return Error.Validation("EMPTY_IMPORT", "The sheet has no text to import. Fill in the language column and try again.");
        }

        if (items.Count > 20000)
        {
            return Error.Validation("IMPORT_TOO_LARGE", "A sheet can have up to 20,000 rows.");
        }

        return await repository.SaveAsync(scope, normalized, Json(items), "Excel import", cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<MyLanguage>> SetMyLanguageAsync(string? language, CancellationToken cancellationToken)
    {
        string? normalized = string.IsNullOrWhiteSpace(language) ? null : Normalize(language);
        if (normalized is not null && !TranslationKeys.IsLanguage(normalized))
        {
            return InvalidLanguage;
        }

        await repository.SetMyLanguageAsync(normalized, cancellationToken).ConfigureAwait(false);
        return new MyLanguage(normalized);
    }

    private static string Normalize(string? code)
    {
        var value = (code ?? string.Empty).Trim();
        var dash = value.IndexOf('-', StringComparison.Ordinal);
        return dash < 0 ? value.ToLowerInvariant() : value[..dash].ToLowerInvariant() + "-" + value[(dash + 1)..].ToUpperInvariant();
    }

    private static string Json(IEnumerable<TranslationItem> items) =>
        JsonSerializer.Serialize(items.Select(i => new { key = i.Key.Trim(), text = i.Text }));
}
