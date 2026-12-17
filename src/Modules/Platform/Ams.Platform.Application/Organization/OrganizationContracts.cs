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

public sealed record SaveBranchRequest(
    string Name, string? OrganizationCode, string? LocationCode, string? ContactName, string? Email, string? Phone,
    string? AddressLine1, string? AddressLine2, string? City, string? State, string? PostalCode, string? Country, bool IsActive, string? RowVersion);

public sealed class SaveBranchRequestValidator : AbstractValidator<SaveBranchRequest>
{
    public SaveBranchRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithErrorCode("INVALID_NAME");
        RuleFor(x => x.OrganizationCode).MaximumLength(50).WithErrorCode("UNKNOWN_ORGANIZATION");
        RuleFor(x => x.LocationCode).MaximumLength(50).WithErrorCode("UNKNOWN_LOCATION");
        RuleFor(x => x.ContactName).MaximumLength(200).WithErrorCode("INVALID_CONTACT");
        RuleFor(x => x.Email).MaximumLength(256).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email)).WithErrorCode("INVALID_EMAIL");
        RuleFor(x => x.Phone).MaximumLength(50).WithErrorCode("INVALID_PHONE");
        RuleFor(x => x.AddressLine1).MaximumLength(200).WithErrorCode("INVALID_ADDRESS");
        RuleFor(x => x.AddressLine2).MaximumLength(200).WithErrorCode("INVALID_ADDRESS");
        RuleFor(x => x.City).MaximumLength(100).WithErrorCode("INVALID_ADDRESS");
        RuleFor(x => x.State).MaximumLength(100).WithErrorCode("INVALID_ADDRESS");
        RuleFor(x => x.PostalCode).MaximumLength(20).WithErrorCode("INVALID_ADDRESS");
        RuleFor(x => x.Country).MaximumLength(100).WithErrorCode("INVALID_ADDRESS");
        RuleFor(x => x.RowVersion).MaximumLength(20).WithErrorCode("INVALID_ROW_VERSION");
    }
}

public sealed record SaveModelRequest(string Name, string? CategoryCode, string? Manufacturer, string? ModelNumber, string? Description, bool IsActive, string? RowVersion);

public sealed class SaveModelRequestValidator : AbstractValidator<SaveModelRequest>
{
    public SaveModelRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithErrorCode("INVALID_NAME");
        RuleFor(x => x.CategoryCode).MaximumLength(50).WithErrorCode("UNKNOWN_CATEGORY");
        RuleFor(x => x.Manufacturer).MaximumLength(200).WithErrorCode("INVALID_MANUFACTURER");
        RuleFor(x => x.ModelNumber).MaximumLength(100).WithErrorCode("INVALID_MODEL_NUMBER");
        RuleFor(x => x.Description).MaximumLength(1000).WithErrorCode("INVALID_DESCRIPTION");
        RuleFor(x => x.RowVersion).MaximumLength(20).WithErrorCode("INVALID_ROW_VERSION");
    }
}
