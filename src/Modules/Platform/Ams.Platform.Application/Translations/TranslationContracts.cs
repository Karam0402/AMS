using FluentValidation;

namespace Ams.Platform.Application.Translations;

/// <summary>A language on offer (Core.Language), with how much of the screen text it has.</summary>
public sealed class LanguageItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string NativeName { get; init; }
    public bool IsRtl { get; init; }
    public int SortOrder { get; init; }
    public bool IsActive { get; init; }
    public int TranslatedKeys { get; init; }
    public int TotalKeys { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public byte[] RowVer { get; init; } = [];

    public string RowVersion => Ams.SharedKernel.Api.RowVersion.Encode(RowVer);
}

/// <summary>The merged screen text of one language. Version changes whenever any of it does.</summary>
public sealed record TranslationBundle(string Language, string Version, IReadOnlyDictionary<string, string>? Resources);

/// <summary>A row of the Translation Manager.</summary>
public sealed class TranslationRow
{
    public required string TextKey { get; init; }
    public string? EnglishText { get; init; }

    /// <summary>The global text in the language.</summary>
    public string? GlobalText { get; init; }

    /// <summary>The organisation's own wording (tenant scope only).</summary>
    public string? OrganisationText { get; init; }

    public DateTime? ModifiedAt { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public int TotalCount { get; init; }
}

public sealed record TranslationPage(IReadOnlyList<TranslationRow> Items, int Total);

/// <summary>Global text (Core.Translation, SYSTEM organisation) or the organisation's own wording (Core.TenantTranslation).</summary>
public enum TranslationScope
{
    Global,
    Tenant,
}

public sealed record TranslationQuery(string Language, string? Search, string? Prefix, bool MissingOnly, int Offset, int Limit);

public sealed record TranslationItem(string Key, string? Text);

public sealed record SaveTranslationsRequest(IReadOnlyList<TranslationItem> Items);

public sealed record TranslationSaveResult(int Added, int Updated, int Removed, int Unchanged);

public sealed record MyLanguage(string? LanguageCode);

public sealed record TranslationFile(byte[] Content, string ContentType, string FileName);

public sealed class SaveTranslationsRequestValidator : AbstractValidator<SaveTranslationsRequest>
{
    public SaveTranslationsRequestValidator()
    {
        RuleFor(x => x.Items).NotNull().Must(i => i.Count is > 0 and <= 20000).WithMessage("Send between 1 and 20,000 texts.").WithErrorCode("INVALID_ITEMS");
        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(i => i.Key).Must(TranslationKeys.IsKey).WithMessage("A key uses letters, digits, dots, dashes and underscores only.").WithErrorCode("INVALID_KEY");
            item.RuleFor(i => i.Text).MaximumLength(2000).WithErrorCode("TEXT_TOO_LONG");
        });
    }
}

public sealed record SaveLanguageRequest(string Name, string NativeName, bool IsRtl, int SortOrder, bool IsActive, string? RowVersion);

public sealed class SaveLanguageRequestValidator : AbstractValidator<SaveLanguageRequest>
{
    public SaveLanguageRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100).WithErrorCode("INVALID_NAME");
        RuleFor(x => x.NativeName).NotEmpty().MaximumLength(100).WithErrorCode("INVALID_NATIVE_NAME");
        RuleFor(x => x.SortOrder).InclusiveBetween(0, 100000).WithErrorCode("INVALID_SORT_ORDER");
        RuleFor(x => x.RowVersion).MaximumLength(20).WithErrorCode("INVALID_ROW_VERSION");
    }
}

public static partial class TranslationKeys
{
    [System.Text.RegularExpressions.GeneratedRegex("^[A-Za-z0-9_.-]{1,200}$", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex KeyPattern();

    [System.Text.RegularExpressions.GeneratedRegex("^[a-z]{2}(-[A-Z]{2})?$", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex LanguagePattern();

    public static bool IsKey(string? key) => key is not null && KeyPattern().IsMatch(key.Trim());

    public static bool IsLanguage(string? code) => code is not null && LanguagePattern().IsMatch(code);
}
