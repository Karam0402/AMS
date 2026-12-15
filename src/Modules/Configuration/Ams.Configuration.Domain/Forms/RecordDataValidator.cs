using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Ams.SharedKernel.Results;

namespace Ams.Configuration.Domain.Forms;

/// <summary>The outcome of checking a record's data against a published form.</summary>
public sealed record RecordValidationResult(JsonObject Data, IReadOnlyList<Error> Errors)
{
    public bool IsValid => Errors.Count == 0;
}

/// <summary>
/// Validates and normalises a record's data against a published form: unknown fields are refused, values are
/// converted to one canonical form per type, rules and conditions are applied, and defaults are filled on create.
/// The same rules are shown to the browser, but this check is the one that counts.
/// </summary>
public static partial class RecordDataValidator
{
    private static readonly TimeSpan PatternTimeout = TimeSpan.FromMilliseconds(100);

    /// <param name="definition">The published form version.</param>
    /// <param name="data">The submitted data: a JSON object keyed by field code.</param>
    /// <param name="lookupItems">Active item codes of each dropdown list the form uses, by list code.</param>
    /// <param name="existing">The record's current data on update (hidden fields keep their stored values), or null on create.</param>
    public static RecordValidationResult Validate(
        FormDefinition definition,
        JsonElement data,
        IReadOnlyDictionary<string, IReadOnlySet<string>> lookupItems,
        JsonObject? existing)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(lookupItems);
        var errors = new List<Error>();
        var values = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);

        if (data.ValueKind != JsonValueKind.Object)
        {
            errors.Add(Error.Validation("INVALID_DATA", "Record data must be a JSON object of field values.", "data"));
            return new RecordValidationResult([], errors);
        }

        var fields = definition.Fields.ToDictionary(f => f.Code, StringComparer.Ordinal);
        foreach (var property in data.EnumerateObject())
        {
            if (!fields.ContainsKey(property.Name))
            {
                errors.Add(Error.Validation("UNKNOWN_FIELD", $"'{property.Name}' is not a field of this form.", "data." + property.Name));
            }
        }

        // Pass 1: convert every visible field's value.
        foreach (var field in definition.Fields)
        {
            if (field.Hidden)
            {
                values[field.Code] = existing?[field.Code]?.DeepClone();
                continue;
            }

            var present = data.TryGetProperty(field.Code, out var raw);
            if (!present && existing is null && field.DefaultValue is not null)
            {
                values[field.Code] = ConvertText(field, field.DefaultValue, lookupItems, out var defaultProblem);
                if (defaultProblem is not null)
                {
                    errors.Add(Error.Validation("INVALID_DEFAULT_VALUE", $"{Name(field)}: the default value is no longer valid ({defaultProblem}).", "data." + field.Code));
                }

                continue;
            }

            if (!present || raw.ValueKind == JsonValueKind.Null)
            {
                values[field.Code] = null;
                continue;
            }

            values[field.Code] = Convert(field, raw, lookupItems, out var problem);
            if (problem is not null)
            {
                errors.Add(Error.Validation("INVALID_VALUE", $"{Name(field)}: {problem}", "data." + field.Code));
            }
        }

        // Pass 2: conditions and required fields, using the converted values.
        foreach (var field in definition.Fields.Where(f => !f.Hidden))
        {
            if (field.VisibleWhen is not null && !Matches(field.VisibleWhen, values))
            {
                values[field.Code] = null;
                continue;
            }

            var required = field.Required || (field.RequiredWhen is not null && Matches(field.RequiredWhen, values));
            if (required && values[field.Code] is null && !errors.Any(e => e.Field == "data." + field.Code))
            {
                errors.Add(Error.Validation("REQUIRED", $"{Name(field)} is required.", "data." + field.Code));
            }
        }

        var result = new JsonObject();
        foreach (var field in definition.Fields)
        {
            if (values.TryGetValue(field.Code, out var value) && value is not null)
            {
                result[field.Code] = value;
            }
        }

        return new RecordValidationResult(result, errors);
    }

    /// <summary>Checks a field's default value when the form is published (dropdown defaults are checked on save).</summary>
    public static bool TryValidateDefault(FormField field, out string? problem)
    {
        ArgumentNullException.ThrowIfNull(field);
        ConvertText(field, field.DefaultValue ?? string.Empty, new Dictionary<string, IReadOnlySet<string>>(), out problem);
        return problem is null;
    }

    /// <summary>Patterns run on the non-backtracking engine, so a bad pattern can't hang the server.</summary>
    public static bool TryCreatePattern(string pattern, out Regex? regex)
    {
        try
        {
            regex = new Regex($"^(?:{pattern})$", RegexOptions.NonBacktracking | RegexOptions.CultureInvariant, PatternTimeout);
            return true;
        }
        catch (ArgumentException)
        {
            regex = null;
            return false;
        }
        catch (NotSupportedException)
        {
            regex = null;
            return false;
        }
    }

    private static string Name(FormField field) => string.IsNullOrWhiteSpace(field.Label) ? field.Code : field.Label;

    private static JsonNode? ConvertText(FormField field, string text, IReadOnlyDictionary<string, IReadOnlySet<string>> lookupItems, out string? problem)
    {
        // Defaults are typed as text; a multi-select default is a comma-separated list of item codes.
        using var document = field.Type == FieldTypes.MultiSelect
            ? JsonDocument.Parse(JsonSerializer.Serialize(text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)))
            : JsonDocument.Parse(JsonSerializer.Serialize(text));
        return Convert(field, document.RootElement, lookupItems, out problem);
    }

    private static JsonNode? Convert(FormField field, JsonElement raw, IReadOnlyDictionary<string, IReadOnlySet<string>> lookupItems, out string? problem)
    {
        problem = null;
        var rules = field.Rules ?? new FieldRules();
        switch (field.Type)
        {
            case FieldTypes.Text:
            case FieldTypes.TextArea:
            case FieldTypes.Email:
            case FieldTypes.Phone:
                return ConvertString(field, raw, rules, out problem);

            case FieldTypes.Number:
                if (!TryGetDecimal(raw, out var whole) || whole != decimal.Truncate(whole) || whole < long.MinValue || whole > long.MaxValue)
                {
                    problem = "enter a whole number.";
                    return null;
                }

                problem = CheckRange(whole, rules);
                return problem is null ? JsonValue.Create((long)whole) : null;

            case FieldTypes.Decimal:
                if (!TryGetDecimal(raw, out var number))
                {
                    problem = "enter a number.";
                    return null;
                }

                problem = CheckRange(number, rules);
                return problem is null ? JsonValue.Create(number) : null;

            case FieldTypes.Date:
                if (raw.ValueKind != JsonValueKind.String
                    || !DateOnly.TryParseExact(raw.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                {
                    problem = "enter a date as YYYY-MM-DD.";
                    return null;
                }

                problem = CheckDate(date, rules);
                return problem is null ? JsonValue.Create(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) : null;

            case FieldTypes.DateTime:
                if (raw.ValueKind != JsonValueKind.String
                    || !DateTimeOffset.TryParse(raw.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var moment))
                {
                    problem = "enter a date and time in ISO 8601 format.";
                    return null;
                }

                var utc = moment.ToUniversalTime();
                problem = CheckDate(DateOnly.FromDateTime(utc.UtcDateTime), rules);
                return problem is null ? JsonValue.Create(utc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)) : null;

            case FieldTypes.Boolean:
                if (raw.ValueKind is JsonValueKind.True or JsonValueKind.False)
                {
                    return JsonValue.Create(raw.GetBoolean());
                }

                if (raw.ValueKind == JsonValueKind.String && bool.TryParse(raw.GetString(), out var flag))
                {
                    return JsonValue.Create(flag);
                }

                problem = "choose yes or no.";
                return null;

            case FieldTypes.Dropdown:
                if (raw.ValueKind != JsonValueKind.String)
                {
                    problem = "choose a value from the list.";
                    return null;
                }

                var choice = raw.GetString()!.Trim();
                if (choice.Length == 0)
                {
                    return null;
                }

                if (!Items(field, lookupItems).Contains(choice))
                {
                    problem = $"'{choice}' is not in the list.";
                    return null;
                }

                return JsonValue.Create(choice);

            case FieldTypes.MultiSelect:
                if (raw.ValueKind != JsonValueKind.Array || raw.EnumerateArray().Any(e => e.ValueKind != JsonValueKind.String))
                {
                    problem = "choose values from the list.";
                    return null;
                }

                var picked = raw.EnumerateArray().Select(e => e.GetString()!.Trim()).Where(s => s.Length > 0).Distinct(StringComparer.Ordinal).ToList();
                var allowed = Items(field, lookupItems);
                var unknown = picked.FirstOrDefault(p => !allowed.Contains(p));
                if (unknown is not null)
                {
                    problem = $"'{unknown}' is not in the list.";
                    return null;
                }

                if (rules.MaxItems is int maxItems && picked.Count > maxItems)
                {
                    problem = $"choose at most {maxItems}.";
                    return null;
                }

                return picked.Count == 0 ? null : new JsonArray(picked.Select(p => (JsonNode?)JsonValue.Create(p)).ToArray());

            default:
                problem = "this field type is not supported.";
                return null;
        }
    }

    private static JsonNode? ConvertString(FormField field, JsonElement raw, FieldRules rules, out string? problem)
    {
        problem = null;
        string text;
        if (raw.ValueKind == JsonValueKind.String)
        {
            text = raw.GetString()!.Trim();
        }
        else if (raw.ValueKind == JsonValueKind.Number && field.Type is FieldTypes.Text or FieldTypes.Phone)
        {
            text = raw.GetRawText();
        }
        else
        {
            problem = "enter text.";
            return null;
        }

        if (text.Length == 0)
        {
            return null;
        }

        var max = Math.Min(rules.MaxLength ?? int.MaxValue, FieldTypes.MaxLengthFor(field.Type));
        if (text.Length > max)
        {
            problem = $"use at most {max} characters.";
        }
        else if (rules.MinLength is int min && text.Length < min)
        {
            problem = $"use at least {min} characters.";
        }
        else if (field.Type == FieldTypes.Email && (text.Length > 256 || !EmailPattern().IsMatch(text)))
        {
            problem = "enter a valid email address.";
        }
        else if (field.Type == FieldTypes.Phone && !PhonePattern().IsMatch(text))
        {
            problem = "enter a valid phone number.";
        }
        else if (rules.AllowedValues is { Count: > 0 } allowedValues && !allowedValues.Contains(text, StringComparer.OrdinalIgnoreCase))
        {
            problem = "this value is not allowed.";
        }
        else if (rules.Pattern is not null && (!TryCreatePattern(rules.Pattern, out var regex) || !regex!.IsMatch(text)))
        {
            problem = rules.PatternMessage ?? "the value is not in the expected format.";
        }

        return problem is null ? JsonValue.Create(text) : null;
    }

    private static bool TryGetDecimal(JsonElement raw, out decimal value)
    {
        if (raw.ValueKind == JsonValueKind.Number)
        {
            return raw.TryGetDecimal(out value);
        }

        value = 0;
        return raw.ValueKind == JsonValueKind.String
            && decimal.TryParse(raw.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out value);
    }

    private static string? CheckRange(decimal value, FieldRules rules) =>
        value < rules.Min ? $"must be at least {rules.Min.Value.ToString(CultureInfo.InvariantCulture)}."
        : value > rules.Max ? $"must be at most {rules.Max.Value.ToString(CultureInfo.InvariantCulture)}."
        : null;

    private static string? CheckDate(DateOnly value, FieldRules rules) =>
        value < rules.MinDate ? $"must be on or after {rules.MinDate.Value:yyyy-MM-dd}."
        : value > rules.MaxDate ? $"must be on or before {rules.MaxDate.Value:yyyy-MM-dd}."
        : null;

    private static IReadOnlySet<string> Items(FormField field, IReadOnlyDictionary<string, IReadOnlySet<string>> lookupItems) =>
        field.LookupList is not null && lookupItems.TryGetValue(field.LookupList, out var items) ? items : new HashSet<string>();

    private static bool Matches(FieldCondition condition, Dictionary<string, JsonNode?> values)
    {
        if (!values.TryGetValue(condition.Field, out var value) || value is null)
        {
            return false;
        }

        IEnumerable<string> texts = value is JsonArray array
            ? array.Select(Text)
            : [Text(value)];
        return texts.Any(t => condition.In.Contains(t, StringComparer.OrdinalIgnoreCase));
    }

    private static string Text(JsonNode? node) => node switch
    {
        null => string.Empty,
        JsonValue v when v.TryGetValue<string>(out var s) => s,
        JsonValue v when v.TryGetValue<bool>(out var b) => b ? "true" : "false",
        _ => node.ToJsonString(),
    };

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.CultureInvariant)]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@"^\+?[0-9 ()\-]{5,30}$", RegexOptions.CultureInvariant)]
    private static partial Regex PhonePattern();
}
