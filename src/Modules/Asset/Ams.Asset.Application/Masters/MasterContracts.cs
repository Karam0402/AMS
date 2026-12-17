using Ams.Asset.Domain;
using FluentValidation;

namespace Ams.Asset.Application.Masters;

public sealed record SaveCategoryRequest(string Name, string? ParentCode, int? UsefulLifeMonths, string? Description, bool IsActive, string? RowVersion);

public sealed record SaveAssetTypeRequest(string Name, string CategoryCode, string? FormCode, string? Description, bool IsActive, string? RowVersion);

/// <summary>A vendor (or customer). TaxNumber is government registration no. 1. LocationCode comes from the location master.</summary>
public sealed record SaveVendorRequest(
    string Name, string? ContactName, string? Email, string? Phone, string? TaxNumber, string? AddressLine1, bool IsActive, string? RowVersion,
    string? RegistrationNo2 = null, string? RegistrationNo3 = null, string? AddressLine2 = null, string? City = null, string? State = null,
    string? PostalCode = null, string? Country = null, byte? Rating = null, bool IsCustomer = false, bool ShowInTicketReportedBy = false,
    bool CreateUser = false, decimal? Amount = null, string? LocationCode = null, string? Notes = null);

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
        RuleFor(x => x.RegistrationNo2).MaximumLength(50).WithErrorCode("INVALID_REGISTRATION");
        RuleFor(x => x.RegistrationNo3).MaximumLength(50).WithErrorCode("INVALID_REGISTRATION");
        RuleFor(x => x.AddressLine1).MaximumLength(200).WithErrorCode("INVALID_ADDRESS");
        RuleFor(x => x.AddressLine2).MaximumLength(200).WithErrorCode("INVALID_ADDRESS");
        RuleFor(x => x.City).MaximumLength(100).WithErrorCode("INVALID_ADDRESS");
        RuleFor(x => x.State).MaximumLength(100).WithErrorCode("INVALID_ADDRESS");
        RuleFor(x => x.PostalCode).MaximumLength(20).WithErrorCode("INVALID_ADDRESS");
        RuleFor(x => x.Country).MaximumLength(100).WithErrorCode("INVALID_ADDRESS");
        RuleFor(x => x.Rating).InclusiveBetween((byte)1, (byte)5).When(x => x.Rating.HasValue).WithErrorCode("INVALID_RATING");
        RuleFor(x => x.Amount).GreaterThanOrEqualTo(0).When(x => x.Amount.HasValue).WithErrorCode("INVALID_AMOUNT");
        RuleFor(x => x.LocationCode).MaximumLength(50).WithErrorCode("INVALID_LOCATION");
        RuleFor(x => x.Notes).MaximumLength(2000).WithErrorCode("INVALID_NOTES");
    }
}
