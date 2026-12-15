using Ams.Configuration.Domain.Forms;

namespace Ams.UnitTests.Configuration;

public class FormDefinitionValidatorTests
{
    private static readonly IReadOnlySet<string> Lists = new HashSet<string> { "STATUS" };

    private static IReadOnlyList<string> Codes(FormDefinition definition, FormDefinition? published = null) =>
        FormDefinitionValidator.Validate(definition, Lists, published).Select(e => e.Code).ToList();

    [Fact]
    public void A_sound_definition_passes()
    {
        var definition = new FormDefinition
        {
            Sections = [new FormSection { Code = "MAIN", Title = "Main", Columns = 2 }],
            Fields =
            [
                new FormField { Code = "SerialNo", Label = "Serial number", Section = "MAIN", Required = true, Unique = true, Rules = new FieldRules { MaxLength = 40 } },
                new FormField { Code = "Status", Label = "Status", Type = FieldTypes.Dropdown, LookupList = "STATUS", DefaultValue = "ANY" },
                new FormField { Code = "Cost", Label = "Cost", Type = FieldTypes.Decimal, Rules = new FieldRules { Min = 0, Max = 100000 }, DefaultValue = "0" },
            ],
        };

        Assert.Empty(Codes(definition));
    }

    [Fact]
    public void Structural_problems_are_all_reported()
    {
        var definition = new FormDefinition
        {
            Fields =
            [
                new FormField { Code = "1bad", Label = "Bad code" },
                new FormField { Code = "Name", Label = "" },
                new FormField { Code = "name", Label = "Duplicate" },
                new FormField { Code = "Kind", Label = "Kind", Type = "colour" },
                new FormField { Code = "Pick", Label = "Pick", Type = FieldTypes.Dropdown, LookupList = "MISSING" },
                new FormField { Code = "Notes", Label = "Notes", Type = FieldTypes.TextArea, Unique = true },
                new FormField { Code = "Where", Label = "Where", Section = "NOWHERE" },
                new FormField { Code = "Self", Label = "Self", RequiredWhen = new FieldCondition { Field = "Self", In = ["x"] } },
            ],
        };

        var codes = Codes(definition);

        Assert.Contains("INVALID_FIELD_CODE", codes);
        Assert.Contains("INVALID_FIELD_LABEL", codes);
        Assert.Contains("DUPLICATE_FIELD_CODE", codes);
        Assert.Contains("UNKNOWN_FIELD_TYPE", codes);
        Assert.Contains("UNKNOWN_LOOKUP_LIST", codes);
        Assert.Contains("NOT_INDEXABLE", codes);
        Assert.Contains("UNKNOWN_SECTION", codes);
        Assert.Contains("INVALID_CONDITION", codes);
    }

    [Theory]
    [InlineData("(a)\\1")]      // back-reference: not supported by the linear-time engine
    [InlineData("(?=a)b")]      // look-ahead
    [InlineData("[unclosed")]
    public void Unsafe_or_broken_patterns_are_refused(string pattern)
    {
        var definition = new FormDefinition { Fields = [new FormField { Code = "F", Label = "F", Rules = new FieldRules { Pattern = pattern } }] };

        Assert.Contains("INVALID_PATTERN", Codes(definition));
    }

    [Fact]
    public void Rules_must_suit_the_field_type()
    {
        var definition = new FormDefinition
        {
            Fields =
            [
                new FormField { Code = "Flag", Label = "Flag", Type = FieldTypes.Boolean, Rules = new FieldRules { MaxLength = 5 } },
                new FormField { Code = "Qty", Label = "Qty", Type = FieldTypes.Number, Rules = new FieldRules { Min = 10, Max = 1 } },
                new FormField { Code = "When", Label = "When", Type = FieldTypes.Date, DefaultValue = "tomorrow" },
            ],
        };

        var codes = Codes(definition);

        Assert.Contains("RULE_NOT_ALLOWED", codes);
        Assert.Contains("INVALID_RANGE_RULE", codes);
        Assert.Contains("INVALID_DEFAULT_VALUE", codes);
    }

    [Fact]
    public void Published_fields_can_be_hidden_but_not_removed_or_retyped()
    {
        var published = new FormDefinition
        {
            Fields = [new FormField { Code = "A", Label = "A" }, new FormField { Code = "B", Label = "B" }, new FormField { Code = "C", Label = "C" }],
        };
        var draft = new FormDefinition
        {
            Fields = [new FormField { Code = "A", Label = "A", Hidden = true }, new FormField { Code = "B", Label = "B", Type = FieldTypes.Number }, new FormField { Code = "D", Label = "D" }],
        };

        var codes = Codes(draft, published);

        Assert.Equal(["FIELD_REMOVED", "FIELD_TYPE_CHANGED"], codes.Order().ToList());
    }
}
