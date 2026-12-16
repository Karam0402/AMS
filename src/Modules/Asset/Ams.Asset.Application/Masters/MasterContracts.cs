using Ams.Asset.Domain;
using FluentValidation;

namespace Ams.Asset.Application.Masters;

public sealed record SaveCategoryRequest(string Name, string? ParentCode, int? UsefulLifeMonths, string? Description, bool IsActive, string? RowVersion);

public sealed record SaveAssetTypeRequest(string Name, string CategoryCode, string? FormCode, string? Description, bool IsActive, string? RowVersion);

public sealed record SaveVendorRequest(string Name, string? ContactName, string? Email, string? Phone, string? TaxNumber, string? Address, bool IsActive, string? RowVersion);

public sealed record MasterSaved(string Code, bool Created);

public sealed class SaveCategoryRequestValidator : AbstractValidator<SaveCategoryRequest>
{
    public SaveCategoryRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithErrorCode("INVALID_NAME");
        RuleFor(x => x.ParentCode).Must(c => c is null || AssetCodes.TryCode(c, out _)).WithMessage("The parent code is not valid.").WithErrorCode("UNKNOWN_PARENT");
        RuleFor(x => x.UsefulLifeMonths).InclusiveBetween(1, 1200).When(x => x.UsefulLifeMonths.HasValue).WithErrorCode("INVALID_USEFUL_LIFE");
        RuleFor(x => x.Description).MaximumLength(500).WithErrorCode("INVALID_DESCRIPTION");
    }
}

public sealed class SaveAssetTypeRequestValidator : AbstractValidator<SaveAssetTypeRequest>
{
    public SaveAssetTypeRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithErrorCode("INVALID_NAME");
        RuleFor(x => x.CategoryCode).Must(c => AssetCodes.TryCode(c, out _)).WithMessage("Choose a category.").WithErrorCode("UNKNOWN_CATEGORY");
        RuleFor(x => x.FormCode).MaximumLength(30).WithErrorCode("UNKNOWN_FORM");
        RuleFor(x => x.Description).MaximumLength(500).WithErrorCode("INVALID_DESCRIPTION");
    }
}

public sealed class SaveVendorRequestValidator : AbstractValidator<SaveVendorRequest>
{
    public SaveVendorRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithErrorCode("INVALID_NAME");
        RuleFor(x => x.ContactName).MaximumLength(200).WithErrorCode("INVALID_CONTACT");
        RuleFor(x => x.Email).MaximumLength(256).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email)).WithErrorCode("INVALID_EMAIL");
        RuleFor(x => x.Phone).MaximumLength(50).WithErrorCode("INVALID_PHONE");
        RuleFor(x => x.TaxNumber).MaximumLength(50).WithErrorCode("INVALID_TAX_NUMBER");
        RuleFor(x => x.Address).MaximumLength(500).WithErrorCode("INVALID_ADDRESS");
    }
}
