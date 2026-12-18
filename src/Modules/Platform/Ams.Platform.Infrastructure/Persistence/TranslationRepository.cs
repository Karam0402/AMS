using Ams.Infrastructure.Data.Sql;
using Ams.Platform.Application.Translations;

namespace Ams.Platform.Infrastructure.Persistence;

internal sealed class TranslationRepository(IStoredProcedureExecutor sp) : ITranslationRepository
{
    public Task<IReadOnlyList<LanguageItem>> ListLanguagesAsync(bool includeInactive, CancellationToken cancellationToken) =>
        sp.QueryAsync<LanguageItem>(new SpCommand("Core.usp_Language_List", new { IncludeInactive = includeInactive }) { SystemScope = true }, cancellationToken);

    public async Task<bool> SaveLanguageAsync(string code, SaveLanguageRequest request, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<bool>(
            new SpCommand("Core.usp_Language_Save", new
            {
                Code = code,
                request.Name,
                request.NativeName,
                request.IsRtl,
                request.SortOrder,
                request.IsActive,
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken).ConfigureAwait(false);

    public Task<TranslationBundle> BundleAsync(string language, bool forTenant, bool versionOnly, CancellationToken cancellationToken)
    {
        var command = forTenant
            ? new SpCommand("Core.usp_Translation_Bundle", new { LanguageCode = language, VersionOnly = versionOnly })
            : new SpCommand("Core.usp_Translation_PublicBundle", new { LanguageCode = language, VersionOnly = versionOnly }) { SystemScope = true };
        return sp.QueryMultipleAsync(command, async grid =>
        {
            var head = await grid.ReadSingleAsync<BundleHead>().ConfigureAwait(false);
            if (versionOnly)
            {
                return new TranslationBundle(head.LanguageCode, head.Version, null);
            }

            var rows = await grid.ReadAsync<BundleRow>().ConfigureAwait(false);
            var resources = rows.ToDictionary(r => r.TextKey, r => r.Text, StringComparer.Ordinal);
            return new TranslationBundle(head.LanguageCode, head.Version, resources);
        }, cancellationToken);
    }

    public Task<IReadOnlyList<TranslationRow>> ListAsync(TranslationScope scope, TranslationQuery query, CancellationToken cancellationToken) =>
        sp.QueryAsync<TranslationRow>(
            new SpCommand("Core.usp_Translation_List", new
            {
                LanguageCode = query.Language,
                Scope = Scope(scope),
                query.Search,
                KeyPrefix = query.Prefix,
                query.MissingOnly,
                query.Offset,
                query.Limit,
            }) { TimeoutSeconds = 120 },
            cancellationToken);

    public async Task<TranslationSaveResult> SaveAsync(TranslationScope scope, string language, string itemsJson, string source, CancellationToken cancellationToken) =>
        (await sp.QuerySingleOrDefaultAsync<TranslationSaveResult>(
            new SpCommand("Core.usp_Translation_Save", new { LanguageCode = language, Scope = Scope(scope), ItemsJson = itemsJson, Source = source }) { TimeoutSeconds = 300 },
            cancellationToken).ConfigureAwait(false))!;

    public Task SetMyLanguageAsync(string? language, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(new SpCommand("Security.usp_User_SetMyLanguage", new { LanguageCode = language }), cancellationToken);

    private static string Scope(TranslationScope scope) => scope == TranslationScope.Global ? "global" : "tenant";

    private sealed class BundleHead
    {
        public string LanguageCode { get; init; } = "en";
        public string Version { get; init; } = string.Empty;
    }

    private sealed class BundleRow
    {
        public string TextKey { get; init; } = string.Empty;
        public string Text { get; init; } = string.Empty;
    }
}
