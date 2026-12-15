using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ams.Configuration.Domain.Forms;

/// <summary>
/// A form's layout and rules, as designed in the Form Builder and stored as JSON on each form version.
/// Field codes are the keys of a record's data object.
/// </summary>
public sealed record FormDefinition
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static FormDefinition Empty { get; } = new();

    public IReadOnlyList<FormSection> Sections { get; init; } = [];

    public IReadOnlyList<FormField> Fields { get; init; } = [];

    public static FormDefinition Parse(string json) =>
        JsonSerializer.Deserialize<FormDefinition>(json, JsonOptions) ?? Empty;

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);
}

public sealed record FormSection
{
    public string Code { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    /// <summary>Layout columns, 1 to 4.</summary>
    public int Columns { get; init; } = 1;

    public int SortOrder { get; init; }
}

public sealed record FormField
{
    public string Code { get; init; } = string.Empty;

    public string Label { get; init; } = string.Empty;

    /// <summary>One of <see cref="FieldTypes"/>.</summary>
    public string Type { get; init; } = FieldTypes.Text;

    public string? Section { get; init; }

    public int SortOrder { get; init; }

    public bool Required { get; init; }

    /// <summary>No two records of the form may share this value.</summary>
    public bool Unique { get; init; }

    /// <summary>The value is matched by the record list search.</summary>
    public bool Searchable { get; init; }

    /// <summary>Retired from the form: not shown and never required. Published fields are hidden rather than removed.</summary>
    public bool Hidden { get; init; }

    public string? Placeholder { get; init; }

    public string? HelpText { get; init; }

    /// <summary>Default for new records, written as the value would be entered, e.g. "true", "2026-01-31", "IN_STOCK".</summary>
    public string? DefaultValue { get; init; }

    /// <summary>Dropdown list code, for dropdown and multiselect fields.</summary>
    public string? LookupList { get; init; }

    public FieldRules? Rules { get; init; }

    /// <summary>The field becomes required when another field has a given value.</summary>
    public FieldCondition? RequiredWhen { get; init; }

    /// <summary>The field is shown only when another field has a given value. Hidden values are cleared on save.</summary>
    public FieldCondition? VisibleWhen { get; init; }
}

public sealed record FieldRules
{
    public int? MinLength { get; init; }

    public int? MaxLength { get; init; }

    public decimal? Min { get; init; }

    public decimal? Max { get; init; }

    /// <summary>Regular expression the whole value must match. Run with a linear-time engine.</summary>
    public string? Pattern { get; init; }

    public string? PatternMessage { get; init; }

    public IReadOnlyList<string>? AllowedValues { get; init; }

    public DateOnly? MinDate { get; init; }

    public DateOnly? MaxDate { get; init; }

    /// <summary>Most items a multiselect may hold.</summary>
    public int? MaxItems { get; init; }
}

/// <summary>A simple condition: the named field's value equals one of the given values (compared as text, case-insensitive).</summary>
public sealed record FieldCondition
{
    public string Field { get; init; } = string.Empty;

    public IReadOnlyList<string> In { get; init; } = [];
}
