using System.Text.RegularExpressions;
using Ams.SharedKernel.Results;

namespace Ams.Configuration.Domain.Forms;

/// <summary>
/// Checks a draft before it is published: structure, field settings and rules, and compatibility with the
/// version already published (published fields can be hidden, never removed or retyped, so old records stay readable).
/// </summary>
public static partial class FormDefinitionValidator
{
    public const int MaxFields = 200;
    public const int MaxSections = 30;

    public static IReadOnlyList<Error> Validate(FormDefinition definition, IReadOnlySet<string> lookupListCodes, FormDefinition? published)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(lookupListCodes);
        var errors = new List<Error>();

        ValidateSections(definition, errors);
        var sectionCodes = definition.Sections.Select(s => s.Code).ToHashSet(StringComparer.Ordinal);

        if (definition.Fields.Count(f => !f.Hidden) == 0)
        {
            errors.Add(Error.Validation("NO_FIELDS", "Add at least one visible field before publishing.", "fields"));
        }

        if (definition.Fields.Count > MaxFields)
        {
            errors.Add(Error.Validation("TOO_MANY_FIELDS", $"A form can have at most {MaxFields} fields.", "fields"));
        }

        var fieldCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < definition.Fields.Count; i++)
        {
            var field = definition.Fields[i];
            var path = $"fields[{i}]";
            if (!CodePattern().IsMatch(field.Code))
            {
                errors.Add(Error.Validation("INVALID_FIELD_CODE", $"Field code '{field.Code}' must start with a letter and use only letters, digits and underscores (at most 50).", path + ".code"));
            }
            else if (!fieldCodes.Add(field.Code))
            {
                errors.Add(Error.Validation("DUPLICATE_FIELD_CODE", $"Field code '{field.Code}' is used more than once.", path + ".code"));
            }

            ValidateField(field, path, sectionCodes, lookupListCodes, errors);
        }

        var codes = definition.Fields.Select(f => f.Code).ToHashSet(StringComparer.Ordinal);
        for (var i = 0; i < definition.Fields.Count; i++)
        {
            var field = definition.Fields[i];
            ValidateCondition(field, field.RequiredWhen, $"fields[{i}].requiredWhen", codes, errors);
            ValidateCondition(field, field.VisibleWhen, $"fields[{i}].visibleWhen", codes, errors);
        }

        if (published is not null)
        {
            ValidateCompatibility(definition, published, errors);
        }

        return errors;
    }

    private static void ValidateSections(FormDefinition definition, List<Error> errors)
    {
        if (definition.Sections.Count > MaxSections)
        {
            errors.Add(Error.Validation("TOO_MANY_SECTIONS", $"A form can have at most {MaxSections} sections.", "sections"));
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < definition.Sections.Count; i++)
        {
            var section = definition.Sections[i];
            var path = $"sections[{i}]";
            if (!CodePattern().IsMatch(section.Code))
            {
                errors.Add(Error.Validation("INVALID_SECTION_CODE", $"Section code '{section.Code}' must start with a letter and use only letters, digits and underscores.", path + ".code"));
            }
            else if (!seen.Add(section.Code))
            {
                errors.Add(Error.Validation("DUPLICATE_SECTION_CODE", $"Section code '{section.Code}' is used more than once.", path + ".code"));
            }

            if (string.IsNullOrWhiteSpace(section.Title) || section.Title.Length > 200)
            {
                errors.Add(Error.Validation("INVALID_SECTION_TITLE", "Each section needs a title of at most 200 characters.", path + ".title"));
            }

            if (section.Columns is < 1 or > 4)
            {
                errors.Add(Error.Validation("INVALID_SECTION_COLUMNS", "Sections have 1 to 4 columns.", path + ".columns"));
            }
        }
    }

    private static void ValidateField(FormField field, string path, HashSet<string> sectionCodes, IReadOnlySet<string> lookupListCodes, List<Error> errors)
    {
        var name = string.IsNullOrWhiteSpace(field.Label) ? field.Code : field.Label;
        if (string.IsNullOrWhiteSpace(field.Label) || field.Label.Length > 200)
        {
            errors.Add(Error.Validation("INVALID_FIELD_LABEL", $"Field '{field.Code}' needs a label of at most 200 characters.", path + ".label"));
        }

        if (!FieldTypes.All.Contains(field.Type))
        {
            errors.Add(Error.Validation("UNKNOWN_FIELD_TYPE", $"'{name}' has an unknown type '{field.Type}'.", path + ".type"));
            return;
        }

        if (field.Section is not null && !sectionCodes.Contains(field.Section))
        {
            errors.Add(Error.Validation("UNKNOWN_SECTION", $"'{name}' is in section '{field.Section}', which does not exist.", path + ".section"));
        }

        if (FieldTypes.UsesLookup(field.Type))
        {
            if (string.IsNullOrWhiteSpace(field.LookupList))
            {
                errors.Add(Error.Validation("LOOKUP_LIST_REQUIRED", $"Choose the dropdown list for '{name}'.", path + ".lookupList"));
            }
            else if (!lookupListCodes.Contains(field.LookupList))
            {
                errors.Add(Error.Validation("UNKNOWN_LOOKUP_LIST", $"'{name}' uses dropdown list '{field.LookupList}', which does not exist.", path + ".lookupList"));
            }
        }
        else if (field.LookupList is not null)
        {
            errors.Add(Error.Validation("LOOKUP_LIST_NOT_ALLOWED", $"Only dropdown and multi-select fields use a dropdown list ('{name}').", path + ".lookupList"));
        }

        if ((field.Unique || field.Searchable) && !FieldTypes.IsIndexable(field.Type))
        {
            errors.Add(Error.Validation("NOT_INDEXABLE", $"'{name}' can't be unique or searchable because of its type.", path + ".type"));
        }

        if (field.Hidden && field.Required)
        {
            errors.Add(Error.Validation("HIDDEN_FIELD_REQUIRED", $"'{name}' is hidden, so it can't be required.", path + ".required"));
        }

        if (field.Placeholder?.Length > 200 || field.HelpText?.Length > 500)
        {
            errors.Add(Error.Validation("TEXT_TOO_LONG", $"Placeholder (200) or help text (500) of '{name}' is too long.", path));
        }

        if (field.Rules is not null)
        {
            ValidateRules(field, name, path + ".rules", field.Rules, errors);
        }

        if (field.DefaultValue is not null && !FieldTypes.UsesLookup(field.Type)
            && !RecordDataValidator.TryValidateDefault(field, out var problem))
        {
            errors.Add(Error.Validation("INVALID_DEFAULT_VALUE", $"Default value of '{name}': {problem}", path + ".defaultValue"));
        }
    }

    private static void ValidateRules(FormField field, string name, string path, FieldRules rules, List<Error> errors)
    {
        var isText = FieldTypes.IsText(field.Type);
        if (rules.MinLength is not null || rules.MaxLength is not null)
        {
            var max = FieldTypes.MaxLengthFor(field.Type);
            if (!isText)
            {
                errors.Add(Error.Validation("RULE_NOT_ALLOWED", $"Length rules apply only to text fields ('{name}').", path));
            }
            else if (rules.MinLength < 0 || rules.MaxLength < 1 || rules.MaxLength > max || rules.MinLength > (rules.MaxLength ?? max))
            {
                errors.Add(Error.Validation("INVALID_LENGTH_RULE", $"Length rules of '{name}' must be between 0 and {max}, with minimum no more than maximum.", path));
            }
        }

        if (rules.Min is not null || rules.Max is not null)
        {
            if (!FieldTypes.IsNumeric(field.Type))
            {
                errors.Add(Error.Validation("RULE_NOT_ALLOWED", $"Minimum and maximum apply only to number fields ('{name}').", path));
            }
            else if (rules.Min > rules.Max)
            {
                errors.Add(Error.Validation("INVALID_RANGE_RULE", $"Minimum of '{name}' is more than its maximum.", path));
            }
        }

        if (rules.Pattern is not null)
        {
            if (!isText)
            {
                errors.Add(Error.Validation("RULE_NOT_ALLOWED", $"Patterns apply only to text fields ('{name}').", path + ".pattern"));
            }
            else if (rules.Pattern.Length > 500 || !RecordDataValidator.TryCreatePattern(rules.Pattern, out _))
            {
                errors.Add(Error.Validation("INVALID_PATTERN", $"The pattern of '{name}' is not a supported regular expression (at most 500 characters, no look-arounds or back-references).", path + ".pattern"));
            }
        }

        if (rules.AllowedValues is not null && (!isText || rules.AllowedValues.Count == 0 || rules.AllowedValues.Count > 500))
        {
            errors.Add(Error.Validation("INVALID_ALLOWED_VALUES", $"Allowed values apply to text fields and need 1 to 500 entries ('{name}'). Use a dropdown for picking from a list.", path + ".allowedValues"));
        }

        if (rules.MinDate is not null || rules.MaxDate is not null)
        {
            if (field.Type is not (FieldTypes.Date or FieldTypes.DateTime))
            {
                errors.Add(Error.Validation("RULE_NOT_ALLOWED", $"Date limits apply only to date fields ('{name}').", path));
            }
            else if (rules.MinDate > rules.MaxDate)
            {
                errors.Add(Error.Validation("INVALID_DATE_RULE", $"Earliest date of '{name}' is after its latest date.", path));
            }
        }

        if (rules.MaxItems is not null && (field.Type != FieldTypes.MultiSelect || rules.MaxItems < 1))
        {
            errors.Add(Error.Validation("INVALID_MAX_ITEMS", $"Maximum items applies only to multi-select fields and must be at least 1 ('{name}').", path + ".maxItems"));
        }
    }

    private static void ValidateCondition(FormField field, FieldCondition? condition, string path, HashSet<string> codes, List<Error> errors)
    {
        if (condition is null)
        {
            return;
        }

        if (condition.Field == field.Code || !codes.Contains(condition.Field))
        {
            errors.Add(Error.Validation("INVALID_CONDITION", $"The condition on '{field.Code}' must refer to another field of this form.", path + ".field"));
        }

        if (condition.In.Count == 0)
        {
            errors.Add(Error.Validation("INVALID_CONDITION", $"The condition on '{field.Code}' needs at least one value.", path + ".in"));
        }
    }

    private static void ValidateCompatibility(FormDefinition draft, FormDefinition published, List<Error> errors)
    {
        var draftFields = draft.Fields.GroupBy(f => f.Code, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (var old in published.Fields)
        {
            if (!draftFields.TryGetValue(old.Code, out var current))
            {
                errors.Add(Error.Validation("FIELD_REMOVED", $"Field '{old.Code}' is already published, so it can't be removed. Hide it instead.", "fields"));
            }
            else if (current.Type != old.Type)
            {
                errors.Add(Error.Validation("FIELD_TYPE_CHANGED", $"Field '{old.Code}' is already published as {old.Type}, so its type can't change. Add a new field instead.", "fields"));
            }
        }
    }

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]{0,49}$", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();
}
