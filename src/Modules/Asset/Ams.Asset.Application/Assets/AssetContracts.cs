using Ams.Asset.Domain;
using FluentValidation;

namespace Ams.Asset.Application.Assets;

/// <summary>
/// The asset form: Asset details, Additional, Purchase, Financial, Allotment and Warranty &amp; AMC. Master fields take codes
/// (categoryCode, statusCode, locationCode ...); assignedTo takes a user name. LinkedAssetTags makes those assets parts of this one.
/// </summary>
public abstract record AssetFormRequest
{
    public string Name { get; init; } = string.Empty;
    public string CategoryCode { get; init; } = string.Empty;
    public string? StatusCode { get; init; }
    public string? LocationCode { get; init; }
    public string? DepartmentCode { get; init; }
    public string? AssignedTo { get; init; }
    public decimal? Latitude { get; init; }
    public decimal? Longitude { get; init; }
    public string? CwipInvoiceId { get; init; }
    public string? Condition { get; init; }
    public string? BrandCode { get; init; }
    public string? ModelCode { get; init; }
    public string? SerialNumber { get; init; }
    public string? Description { get; init; }
    public IReadOnlyList<string>? LinkedAssetTags { get; init; }
    public string? VendorCode { get; init; }
    public string? PurchaseOrderNo { get; init; }
    public string? InvoiceNumber { get; init; }
    public DateOnly? InvoiceDate { get; init; }
    public DateOnly? PurchaseDate { get; init; }
    public decimal? PurchaseCost { get; init; }
    public decimal? CapitalizationPrice { get; init; }
    public DateOnly? CapitalizationDate { get; init; }
    public DateOnly? EndOfLife { get; init; }
    public decimal? DepreciationPercent { get; init; }
    public decimal? AccumulatedDepreciation { get; init; }
    public decimal? ScrapValue { get; init; }
    public decimal? IncomeTaxDepreciationPercent { get; init; }
    public string? Remarks { get; init; }
    public string? WarrantyVendorCode { get; init; }
    public string? AmcVendorCode { get; init; }
    public DateOnly? WarrantyStart { get; init; }
    public DateOnly? WarrantyExpiry { get; init; }
    public DateOnly? AmcStart { get; init; }
    public DateOnly? AmcEnd { get; init; }
    public DateOnly? InsuranceStart { get; init; }
    public DateOnly? InsuranceEnd { get; init; }
}

/// <summary>A new asset. Leave AssetTag empty to have one generated (AST-000001 ...).</summary>
public sealed record RegisterAssetRequest : AssetFormRequest
{
    public string? AssetTag { get; init; }
}

public sealed record UpdateAssetRequest : AssetFormRequest
{
    public string? RowVersion { get; init; }
}

/// <summary>A lifecycle step. Which fields matter depends on the action; see the endpoint summaries.</summary>
public sealed record MoveAssetRequest(
    string? UserName,
    string? LocationCode,
    string? DepartmentCode,
    string? Status,
    string? Condition,
    DateOnly? EffectiveDate,
    string? Remarks,
    string? DisposalMethod,
    decimal? DisposalValue,
    string? RowVersion,
    string? StatusCode = null,
    string? VendorCode = null,
    IReadOnlyList<string>? CcUserNames = null);

/// <summary>
/// One lifecycle step for many assets (the asset register's bulk actions). The fields mean what they mean on a single
/// move; there is no row version, because the assets are chosen from a list rather than edited.
/// </summary>
public sealed record BulkMoveAssetRequest(
    IReadOnlyList<string> AssetTags,
    string? UserName,
    string? LocationCode,
    string? DepartmentCode,
    string? Condition,
    DateOnly? EffectiveDate,
    string? Remarks,
    string? DisposalMethod,
    decimal? DisposalValue,
    string? StatusCode = null,
    string? VendorCode = null,
    IReadOnlyList<string>? CcUserNames = null);

/// <summary>What happened to one asset of a bulk step: saved (Ok), or skipped with the reason.</summary>
public sealed record BulkMoveItem(string AssetTag, bool Ok, string? Code, string? Message, string? Status);

public sealed record BulkMoveResult(int Succeeded, int Failed, IReadOnlyList<BulkMoveItem> Items);

public sealed class BulkMoveAssetRequestValidator : AbstractValidator<BulkMoveAssetRequest>
{
    public const int MaxAssets = 500;

    public BulkMoveAssetRequestValidator()
    {
        RuleFor(x => x.AssetTags).NotEmpty().WithName("assetTags").WithMessage("Choose at least one asset.").WithErrorCode("INVALID_ASSET_LIST");
        RuleFor(x => x.AssetTags).Must(t => t is null || t.Count <= MaxAssets).WithName("assetTags").WithMessage($"Choose at most {MaxAssets} assets at a time.").WithErrorCode("TOO_MANY_ASSETS");
        RuleForEach(x => x.AssetTags).NotEmpty().MaximumLength(60).WithErrorCode("INVALID_ASSET_LIST");
        RuleFor(x => x.UserName).MaximumLength(100).WithErrorCode("UNKNOWN_USER");
        RuleFor(x => x.Remarks).MaximumLength(500).WithErrorCode("INVALID_REMARKS");
        RuleFor(x => x.Condition).Must(AssetCodes.IsConditionCode).WithErrorCode("INVALID_CONDITION");
        RuleFor(x => x.DisposalValue).GreaterThanOrEqualTo(0).When(x => x.DisposalValue.HasValue).WithErrorCode("INVALID_DISPOSAL_VALUE");
        RuleFor(x => x.StatusCode).MaximumLength(50).WithErrorCode("UNKNOWN_STATUS");
        RuleFor(x => x.VendorCode).MaximumLength(50).WithErrorCode("UNKNOWN_VENDOR");
        RuleFor(x => x.CcUserNames).Must(c => c is null || c.Count <= 20).WithMessage("Person CC can have at most 20 people.").WithErrorCode("TOO_MANY_CC");
        RuleForEach(x => x.CcUserNames).NotEmpty().MaximumLength(100).WithErrorCode("UNKNOWN_CC_USER");
    }
}

public sealed record AssetRegistered(string AssetTag);

public abstract class AssetFormValidator<T> : AbstractValidator<T>
    where T : AssetFormRequest
{
    protected AssetFormValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithName("name").WithErrorCode("INVALID_NAME");
        RuleFor(x => x.CategoryCode).Must(c => AssetCodes.TryCode(c, out _)).WithName("categoryCode").WithMessage("Choose a category.").WithErrorCode("UNKNOWN_CATEGORY");
        RuleFor(x => x.LocationCode).NotEmpty().WithName("locationCode").WithMessage("Choose a location.").WithErrorCode("LOCATION_REQUIRED");
        RuleFor(x => x.Condition).Must(AssetCodes.IsConditionCode).WithName("condition")
            .WithMessage("Choose a condition from Application Master › Conditions.").WithErrorCode("INVALID_CONDITION");
        RuleFor(x => x.Latitude).InclusiveBetween(-90m, 90m).When(x => x.Latitude.HasValue).WithName("latitude").WithErrorCode("INVALID_GEO");
        RuleFor(x => x.Longitude).InclusiveBetween(-180m, 180m).When(x => x.Longitude.HasValue).WithName("longitude").WithErrorCode("INVALID_GEO");
        RuleFor(x => x).Must(x => x.Latitude.HasValue == x.Longitude.HasValue).WithName("longitude").WithMessage("Give both latitude and longitude, or neither.").WithErrorCode("INVALID_GEO");
        RuleFor(x => x.SerialNumber).MaximumLength(100).WithName("serialNumber").WithErrorCode("INVALID_SERIAL");
        RuleFor(x => x.Description).MaximumLength(1000).WithName("description").WithErrorCode("INVALID_DESCRIPTION");
        RuleFor(x => x.Remarks).MaximumLength(500).WithName("remarks").WithErrorCode("INVALID_REMARKS");
        RuleFor(x => x.CwipInvoiceId).MaximumLength(50).WithName("cwipInvoiceId").WithErrorCode("INVALID_CWIP");
        RuleFor(x => x.PurchaseOrderNo).MaximumLength(50).WithName("purchaseOrderNo").WithErrorCode("INVALID_PO");
        RuleFor(x => x.InvoiceNumber).MaximumLength(50).WithName("invoiceNumber").WithErrorCode("INVALID_INVOICE");
        RuleFor(x => x.LinkedAssetTags).Must(l => l is null || l.Count <= 200).WithName("linkedAssetTags").WithMessage("Link at most 200 assets.").WithErrorCode("UNKNOWN_LINKED_ASSET");
        RuleForEach(x => x.LinkedAssetTags).Must(t => AssetCodes.TryTag(t, out _)).WithName("linkedAssetTags").WithErrorCode("UNKNOWN_LINKED_ASSET");
        Money(x => x.PurchaseCost, "purchaseCost");
        Money(x => x.CapitalizationPrice, "capitalizationPrice");
        Money(x => x.AccumulatedDepreciation, "accumulatedDepreciation");
        Money(x => x.ScrapValue, "scrapValue");
        Percent(x => x.DepreciationPercent, "depreciationPercent");
        Percent(x => x.IncomeTaxDepreciationPercent, "incomeTaxDepreciationPercent");
        Range(x => x.WarrantyStart, x => x.WarrantyExpiry, "warrantyExpiry", "Warranty must end on or after it starts.", "INVALID_WARRANTY");
        Range(x => x.AmcStart, x => x.AmcEnd, "amcEnd", "AMC must end on or after it starts.", "INVALID_AMC");
        Range(x => x.InsuranceStart, x => x.InsuranceEnd, "insuranceEnd", "Insurance must end on or after it starts.", "INVALID_INSURANCE");
        RuleFor(x => x.PurchaseDate).LessThanOrEqualTo(_ => DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1))).When(x => x.PurchaseDate.HasValue)
            .WithName("purchaseDate").WithMessage("The purchase date cannot be in the future.").WithErrorCode("FUTURE_DATE");
    }

    private void Money(System.Linq.Expressions.Expression<Func<T, decimal?>> field, string name) =>
        RuleFor(field).GreaterThanOrEqualTo(0).WithName(name).WithMessage("Amounts cannot be negative.").WithErrorCode("INVALID_AMOUNT");

    private void Percent(System.Linq.Expressions.Expression<Func<T, decimal?>> field, string name) =>
        RuleFor(field).InclusiveBetween(0m, 100m).WithName(name).WithMessage("Percentages are between 0 and 100.").WithErrorCode("INVALID_PERCENT");

    private void Range(Func<T, DateOnly?> start, System.Linq.Expressions.Expression<Func<T, DateOnly?>> end, string name, string message, string code) =>
        RuleFor(end).Must((x, e) => !e.HasValue || start(x) is not { } s || e.Value >= s).WithName(name).WithMessage(message).WithErrorCode(code);
}

public sealed class RegisterAssetRequestValidator : AssetFormValidator<RegisterAssetRequest>
{
    public RegisterAssetRequestValidator() =>
        RuleFor(x => x.AssetTag).Must(t => string.IsNullOrWhiteSpace(t) || AssetCodes.TryTag(t, out _)).WithName("assetTag")
            .WithMessage("Asset codes use capital letters, digits and . _ - (up to 60).").WithErrorCode("INVALID_ASSET_TAG");
}

public sealed class UpdateAssetRequestValidator : AssetFormValidator<UpdateAssetRequest>
{
}

public sealed class MoveAssetRequestValidator : AbstractValidator<MoveAssetRequest>
{
    public MoveAssetRequestValidator()
    {
        RuleFor(x => x.UserName).MaximumLength(100).WithErrorCode("UNKNOWN_USER");
        RuleFor(x => x.Remarks).MaximumLength(500).WithErrorCode("INVALID_REMARKS");
        RuleFor(x => x.Condition).Must(AssetCodes.IsConditionCode).WithErrorCode("INVALID_CONDITION");
        RuleFor(x => x.DisposalValue).GreaterThanOrEqualTo(0).When(x => x.DisposalValue.HasValue).WithErrorCode("INVALID_DISPOSAL_VALUE");
        RuleFor(x => x.StatusCode).MaximumLength(50).WithErrorCode("UNKNOWN_STATUS");
        RuleFor(x => x.VendorCode).MaximumLength(50).WithErrorCode("UNKNOWN_VENDOR");
        RuleFor(x => x.CcUserNames).Must(c => c is null || c.Count <= 20).WithMessage("Person CC can have at most 20 people.").WithErrorCode("TOO_MANY_CC");
        RuleForEach(x => x.CcUserNames).NotEmpty().MaximumLength(100).WithErrorCode("UNKNOWN_CC_USER");
    }
}
