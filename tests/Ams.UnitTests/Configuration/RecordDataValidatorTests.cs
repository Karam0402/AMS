using System.Text.Json;
using System.Text.Json.Nodes;
using Ams.Configuration.Domain.Forms;

namespace Ams.UnitTests.Configuration;

public class RecordDataValidatorTests
{
    private static readonly IReadOnlyDictionary<string, IReadOnlySet<string>> Lookups = new Dictionary<string, IReadOnlySet<string>>
    {
        ["STATUS"] = new HashSet<string> { "IN_STOCK", "ASSIGNED" },
        ["TAGS"] = new HashSet<string> { "A", "B", "C" },
    };

    private static FormDefinition Form(params FormField[] fields) => new() { Fields = fields };

    private static RecordValidationResult Check(FormDefinition form, string json, JsonObject? existing = null)
    {
        using var document = JsonDocument.Parse(json);
        return RecordDataValidator.Validate(form, document.RootElement.Clone(), Lookups, existing);
    }

    [Fact]
    public void Values_are_converted_to_one_form_per_type()
    {
        var form = Form(
            new FormField { Code = "N", Label = "N", Type = FieldTypes.Number },
            new FormField { Code = "D", Label = "D", Type = FieldTypes.Decimal },
            new FormField { Code = "Day", Label = "Day", Type = FieldTypes.Date },
            new FormField { Code = "At", Label = "At", Type = FieldTypes.DateTime },
            new FormField { Code = "Ok", Label = "Ok", Type = FieldTypes.Boolean },
            new FormField { Code = "Tags", Label = "Tags", Type = FieldTypes.MultiSelect, LookupList = "TAGS" });

        var result = Check(form, """{"N":"42","D":12.50,"Day":"2026-02-28","At":"2026-02-28T10:00:00+05:30","Ok":"true","Tags":["A","B","A"]}""");

        Assert.True(result.IsValid);
        Assert.Equal(42L, result.Data["N"]!.GetValue<long>());
        Assert.Equal(12.50m, result.Data["D"]!.GetValue<decimal>());
        Assert.Equal("2026-02-28", result.Data["Day"]!.GetValue<string>());
        Assert.Equal("2026-02-28T04:30:00Z", result.Data["At"]!.GetValue<string>());
        Assert.True(result.Data["Ok"]!.GetValue<bool>());
        Assert.Equal(["A", "B"], result.Data["Tags"]!.AsArray().Select(t => t!.GetValue<string>()));
    }

    [Theory]
    [InlineData(FieldTypes.Number, "1.5")]
    [InlineData(FieldTypes.Date, "\"28/02/2026\"")]
    [InlineData(FieldTypes.Email, "\"not-an-email\"")]
    [InlineData(FieldTypes.Phone, "\"call me\"")]
    [InlineData(FieldTypes.Boolean, "\"maybe\"")]
    [InlineData(FieldTypes.Text, "{\"nested\":true}")]
    public void Wrong_values_are_refused(string type, string value)
    {
        var result = Check(Form(new FormField { Code = "F", Label = "F", Type = type }), $$"""{"F":{{value}}}""");

        Assert.Equal("data.F", Assert.Single(result.Errors).Field);
    }

    [Fact]
    public void Unknown_fields_and_values_outside_the_list_are_refused()
    {
        var form = Form(new FormField { Code = "Status", Label = "Status", Type = FieldTypes.Dropdown, LookupList = "STATUS" });

        var result = Check(form, """{"Status":"LOST","Extra":1}""");

        Assert.Contains(result.Errors, e => e.Code == "UNKNOWN_FIELD" && e.Field == "data.Extra");
        Assert.Contains(result.Errors, e => e.Code == "INVALID_VALUE" && e.Field == "data.Status");
    }

    [Fact]
    public void Conditions_make_fields_required_or_clear_them()
    {
        var form = Form(
            new FormField { Code = "Status", Label = "Status", Type = FieldTypes.Dropdown, LookupList = "STATUS" },
            new FormField { Code = "AssignedTo", Label = "Assigned to", RequiredWhen = new FieldCondition { Field = "Status", In = ["ASSIGNED"] } },
            new FormField { Code = "Note", Label = "Note", VisibleWhen = new FieldCondition { Field = "Status", In = ["ASSIGNED"] } });

        var missing = Check(form, """{"Status":"ASSIGNED"}""");
        var hidden = Check(form, """{"Status":"IN_STOCK","Note":"dropped"}""");

        Assert.Equal("REQUIRED", Assert.Single(missing.Errors).Code);
        Assert.True(hidden.IsValid);
        Assert.False(hidden.Data.ContainsKey("Note"));
    }

    [Fact]
    public void Defaults_apply_on_create_only_and_hidden_fields_keep_stored_values()
    {
        var form = Form(
            new FormField { Code = "Status", Label = "Status", Type = FieldTypes.Dropdown, LookupList = "STATUS", DefaultValue = "IN_STOCK" },
            new FormField { Code = "Legacy", Label = "Legacy", Hidden = true });

        var created = Check(form, "{}");
        var updated = Check(form, """{"Legacy":"overwrite attempt"}""", new JsonObject { ["Legacy"] = "kept" });

        Assert.Equal("IN_STOCK", created.Data["Status"]!.GetValue<string>());
        Assert.False(updated.Data.ContainsKey("Status"));
        Assert.Equal("kept", updated.Data["Legacy"]!.GetValue<string>());
    }

    [Fact]
    public void Text_rules_are_applied()
    {
        var form = Form(new FormField
        {
            Code = "Tag",
            Label = "Asset tag",
            Rules = new FieldRules { MinLength = 4, MaxLength = 10, Pattern = "AT-[0-9]+", PatternMessage = "use AT-123" },
        });

        Assert.True(Check(form, """{"Tag":"AT-1234"}""").IsValid);
        Assert.Contains("use AT-123", Assert.Single(Check(form, """{"Tag":"XX-1234"}""").Errors).Message);
        Assert.Single(Check(form, """{"Tag":"AT-123456789"}""").Errors);
    }
}
