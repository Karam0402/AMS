using FluentValidation;

namespace Ams.Platform.Application.Organization;

public sealed record SaveOrganizationRequest(string Name, bool IsActive, System.Text.Json.JsonElement? ExtraFields, string? RowVersion);

/// <summary>A department or location. LocationType and Address apply to locations only.</summary>
public sealed record SaveTreeNodeRequest(
    string Name,
    string? ParentCode,
    string? OrganizationCode,
    string? LocationType,
    string? Address,
    bool IsActive,
    System.Text.Json.JsonElement? ExtraFields,
    string? RowVersion);

public sealed record ImportRequest(IReadOnlyList<ImportRowRequest> Rows);

public sealed record ImportRowRequest(string? Code, string? Name, string? ParentCode, string? LocationType, string? Address);

public sealed record SaveMasterFormRequest(string? FormCode);

public sealed record Saved(string Code, bool Created);

internal static class OrganizationRules
{
    public const int MaxExtraJsonLength = 65_536;

    public static bool IsObjectOrNull(System.Text.Json.JsonElement? value) =>
        value is null || value.Value.ValueKind is System.Text.Json.JsonValueKind.Object or System.Text.Json.JsonValueKind.Null;

    public static string? ToJson(System.Text.Json.JsonElement? value) =>
        value is null || value.Value.ValueKind == System.Text.Json.JsonValueKind.Null ? null : value.Value.GetRawText();
}

public sealed record SaveStatusRequest(string Name, string StatusTypeCode, string? ParentCode, string? Description, int? SortOrder, bool IsActive, IReadOnlyList<string>? CategoryCodes, string? RowVersion);

public sealed class SaveStatusRequestValidator : AbstractValidator<SaveStatusRequest>
{
    public SaveStatusRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100).WithErrorCode("INVALID_NAME");
        RuleFor(x => x.StatusTypeCode).NotEmpty().MaximumLength(20).WithMessage("Choose a status type.").WithErrorCode("UNKNOWN_STATUS_TYPE");
        RuleFor(x => x.ParentCode).MaximumLength(50).WithErrorCode("UNKNOWN_PARENT");
        RuleFor(x => x.Description).MaximumLength(500).WithErrorCode("INVALID_DESCRIPTION");
        RuleFor(x => x.SortOrder).InclusiveBetween(0, 100000).When(x => x.SortOrder is not null).WithErrorCode("INVALID_SORT_ORDER");
        RuleFor(x => x.CategoryCodes).Must(c => c is null || c.Count <= 500).WithMessage("At most 500 categories.").WithErrorCode("INVALID_CATEGORIES");
        RuleForEach(x => x.CategoryCodes).NotEmpty().MaximumLength(50).WithErrorCode("INVALID_CATEGORIES");
        RuleFor(x => x.RowVersion).MaximumLength(20).WithErrorCode("INVALID_ROW_VERSION");
    }
}

public sealed class SaveOrganizationRequestValidator : AbstractValidator<SaveOrganizationRequest>
{
    public SaveOrganizationRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithErrorCode("INVALID_NAME");
        RuleFor(x => x.ExtraFields).Must(OrganizationRules.IsObjectOrNull).WithMessage("Extra fields must be a JSON object.").WithErrorCode("INVALID_EXTRA_FIELDS")
            .Must(e => (OrganizationRules.ToJson(e)?.Length ?? 0) <= OrganizationRules.MaxExtraJsonLength).WithMessage("Extra fields are too large.").WithErrorCode("INVALID_EXTRA_FIELDS");
        RuleFor(x => x.RowVersion).MaximumLength(20).WithErrorCode("INVALID_ROW_VERSION");
    }
}

public sealed class SaveTreeNodeRequestValidator : AbstractValidator<SaveTreeNodeRequest>
{
    public SaveTreeNodeRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithErrorCode("INVALID_NAME");
        RuleFor(x => x.ParentCode).MaximumLength(50).WithErrorCode("INVALID_PARENT");
        RuleFor(x => x.OrganizationCode).MaximumLength(50).WithErrorCode("INVALID_ORGANIZATION");
        RuleFor(x => x.LocationType).MaximumLength(30).WithErrorCode("INVALID_LOCATION_TYPE");
        RuleFor(x => x.Address).MaximumLength(500).WithErrorCode("INVALID_ADDRESS");
        RuleFor(x => x.ExtraFields).Must(OrganizationRules.IsObjectOrNull).WithMessage("Extra fields must be a JSON object.").WithErrorCode("INVALID_EXTRA_FIELDS")
            .Must(e => (OrganizationRules.ToJson(e)?.Length ?? 0) <= OrganizationRules.MaxExtraJsonLength).WithMessage("Extra fields are too large.").WithErrorCode("INVALID_EXTRA_FIELDS");
        RuleFor(x => x.RowVersion).MaximumLength(20).WithErrorCode("INVALID_ROW_VERSION");
    }
}

public sealed class ImportRequestValidator : AbstractValidator<ImportRequest>
{
    public ImportRequestValidator()
    {
        RuleFor(x => x.Rows).NotEmpty().WithErrorCode("INVALID_IMPORT")
            .Must(r => r is null || r.Count <= 5000).WithMessage("Import at most 5,000 rows at a time.").WithErrorCode("IMPORT_TOO_LARGE");
    }
}

public sealed record SaveBrandRequest(string Name, string? Description, bool IsActive, string? RowVersion);

public sealed class SaveBrandRequestValidator : AbstractValidator<SaveBrandRequest>
{
    public SaveBrandRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithErrorCode("INVALID_NAME");
        RuleFor(x => x.Description).MaximumLength(500).WithErrorCode("INVALID_DESCRIPTION");
        RuleFor(x => x.RowVersion).MaximumLength(20).WithErrorCode("INVALID_ROW_VERSION");
    }
}

public sealed record SaveConditionRequest(string Name, string? Description, bool IsDamaged, int SortOrder, bool IsActive, string? RowVersion);

public sealed class SaveConditionRequestValidator : AbstractValidator<SaveConditionRequest>
{
    public SaveConditionRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100).WithErrorCode("INVALID_NAME");
        RuleFor(x => x.Description).MaximumLength(500).WithErrorCode("INVALID_DESCRIPTION");
        RuleFor(x => x.SortOrder).InclusiveBetween(0, 100000).WithErrorCode("INVALID_SORT_ORDER");
        RuleFor(x => x.RowVersion).MaximumLength(20).WithErrorCode("INVALID_ROW_VERSION");
    }
}

public sealed record SaveModelRequest(string Name, string? CategoryCode, string? BrandCode, string? ModelNumber, string? Description, bool IsActive, string? RowVersion);

public sealed class SaveModelRequestValidator : AbstractValidator<SaveModelRequest>
{
    public SaveModelRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithErrorCode("INVALID_NAME");
        RuleFor(x => x.CategoryCode).MaximumLength(50).WithErrorCode("UNKNOWN_CATEGORY");
        RuleFor(x => x.BrandCode).MaximumLength(50).WithErrorCode("UNKNOWN_BRAND");
        RuleFor(x => x.ModelNumber).MaximumLength(100).WithErrorCode("INVALID_MODEL_NUMBER");
        RuleFor(x => x.Description).MaximumLength(1000).WithErrorCode("INVALID_DESCRIPTION");
        RuleFor(x => x.RowVersion).MaximumLength(20).WithErrorCode("INVALID_ROW_VERSION");
    }
}

public sealed record SaveTaxGroupRequest(string Name, bool IsActive, string? RowVersion);

public sealed class SaveTaxGroupRequestValidator : AbstractValidator<SaveTaxGroupRequest>
{
    public SaveTaxGroupRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithErrorCode("INVALID_NAME");
        RuleFor(x => x.RowVersion).MaximumLength(20).WithErrorCode("INVALID_ROW_VERSION");
    }
}

public sealed record SaveTaxRateRequest(string Name, decimal RatePercent, string TaxGroupCode, bool IsActive, string? RowVersion);

public sealed class SaveTaxRateRequestValidator : AbstractValidator<SaveTaxRateRequest>
{
    public SaveTaxRateRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithErrorCode("INVALID_NAME");
        RuleFor(x => x.RatePercent).InclusiveBetween(0m, 100m).PrecisionScale(7, 3, true)
            .WithMessage("The tax rate must be a percentage from 0 to 100, with at most 3 decimals.").WithErrorCode("INVALID_TAX_RATE");
        RuleFor(x => x.TaxGroupCode).NotEmpty().MaximumLength(50).WithMessage("Choose a tax group.").WithErrorCode("UNKNOWN_TAX_GROUP");
        RuleFor(x => x.RowVersion).MaximumLength(20).WithErrorCode("INVALID_ROW_VERSION");
    }
}

public sealed record SaveLabelTemplateRequest(
    string Name, string SourceType, string? FormCode, string Unit, decimal Width, decimal Height,
    string? LayoutJson, string? DesignJson, bool IsDefault, bool IsActive, string? RowVersion);

public sealed class SaveLabelTemplateRequestValidator : AbstractValidator<SaveLabelTemplateRequest>
{
    private static readonly string[] Sources = ["Asset", "Location", "Department", "Ticket", "Vendor", "Form"];

    public SaveLabelTemplateRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithErrorCode("INVALID_NAME");
        RuleFor(x => x.SourceType).Must(s => Sources.Contains(s)).WithMessage("Choose what the labels are for.").WithErrorCode("INVALID_SOURCE");
        RuleFor(x => x.FormCode).NotEmpty().When(x => x.SourceType == "Form").WithMessage("Choose the form.").WithErrorCode("FORM_REQUIRED");
        RuleFor(x => x.FormCode).MaximumLength(30).WithErrorCode("UNKNOWN_FORM");
        RuleFor(x => x.Unit).Must(u => u is "mm" or "in").WithMessage("The unit must be mm or inch.").WithErrorCode("INVALID_UNIT");
        RuleFor(x => x.Width).GreaterThan(0).LessThanOrEqualTo(1000).WithErrorCode("INVALID_SIZE");
        RuleFor(x => x.Height).GreaterThan(0).LessThanOrEqualTo(1000).WithErrorCode("INVALID_SIZE");
        RuleFor(x => x.LayoutJson).MaximumLength(2000).WithErrorCode("INVALID_DESIGN");
        RuleFor(x => x.DesignJson).MaximumLength(200_000).WithMessage("The label design is too large.").WithErrorCode("INVALID_DESIGN");
        RuleFor(x => x.RowVersion).MaximumLength(20).WithErrorCode("INVALID_ROW_VERSION");
    }
}
