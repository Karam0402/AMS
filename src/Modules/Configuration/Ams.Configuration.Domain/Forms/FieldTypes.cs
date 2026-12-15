namespace Ams.Configuration.Domain.Forms;

/// <summary>Built-in field types. Must match Configuration.FieldType.</summary>
public static class FieldTypes
{
    public const string Text = "text";
    public const string TextArea = "textarea";
    public const string Number = "number";
    public const string Decimal = "decimal";
    public const string Date = "date";
    public const string DateTime = "datetime";
    public const string Boolean = "boolean";
    public const string Dropdown = "dropdown";
    public const string MultiSelect = "multiselect";
    public const string Email = "email";
    public const string Phone = "phone";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        Text, TextArea, Number, Decimal, Date, DateTime, Boolean, Dropdown, MultiSelect, Email, Phone,
    };

    /// <summary>Default and absolute maximum text length, so values fit the search index (400) or a long text (4000).</summary>
    public static int MaxLengthFor(string type) => type == TextArea ? 4000 : 400;

    public static bool IsText(string type) => type is Text or TextArea or Email or Phone;

    public static bool IsNumeric(string type) => type is Number or Decimal;

    public static bool UsesLookup(string type) => type is Dropdown or MultiSelect;

    /// <summary>Types whose value is one scalar the database can index for search and uniqueness.</summary>
    public static bool IsIndexable(string type) => type is not (TextArea or MultiSelect or Boolean);
}
