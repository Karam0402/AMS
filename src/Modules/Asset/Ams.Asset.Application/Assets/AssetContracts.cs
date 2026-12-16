using System.Text.Json;
using Ams.Asset.Domain;
using FluentValidation;

namespace Ams.Asset.Application.Assets;

/// <summary>A new asset. Leave AssetTag empty to have one generated (AST-000001 ...). CustomFields follow the asset type's form.</summary>
public sealed record RegisterAssetRequest(
    string? AssetTag,
    string Name,
    string TypeCode,
    string? Classification,
    string? SerialNumber,
    string? Manufacturer,
    string? Model,
    string? Description,
    string? Condition,
    string? LocationCode,
    string? DepartmentCode,
    string? VendorCode,
    DateOnly? PurchaseDate,
    decimal? PurchaseCost,
    string? CurrencyCode,
    string? InvoiceNumber,
    string? PurchaseOrderNo,
    DateOnly? WarrantyStart,
    DateOnly? WarrantyExpiry,
    string? WarrantyNotes,
    JsonElement? CustomFields);

public sealed record UpdateAssetRequest(
    string Name,
    string TypeCode,
    string? Classification,
    string? SerialNumber,
    string? Manufacturer,
    string? Model,
    string? Description,
    string? Condition,
    string? VendorCode,
    DateOnly? PurchaseDate,
    decimal? PurchaseCost,
    string? CurrencyCode,
    string? InvoiceNumber,
    string? PurchaseOrderNo,
    DateOnly? WarrantyStart,
    DateOnly? WarrantyExpiry,
    string? WarrantyNotes,
    JsonElement? CustomFields,
    string? RowVersion);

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
    string? RowVersion);

public sealed record AssetRegistered(string AssetTag);

internal static class AssetRules
{
    public static void Common<T>(AbstractValidator<T> v, Func<T, string> name, Func<T, string> type, Func<T, string?> classification, Func<T, string?> condition,
        Func<T, decimal?> cost, Func<T, DateOnly?> warrantyStart, Func<T, DateOnly?> warrantyExpiry, Func<T, string?> currency)
    {
        v.RuleFor(x => name(x)).NotEmpty().MaximumLength(200).WithName("name").WithErrorCode("INVALID_NAME");
        v.RuleFor(x => type(x)).Must(t => AssetCodes.TryCode(t, out _)).WithName("typeCode").WithMessage("Choose an asset type.").WithErrorCode("UNKNOWN_ASSET_TYPE");
        v.RuleFor(x => classification(x)).Must(c => c is null || AssetCodes.Classifications.Contains(c)).WithName("classification")
            .WithMessage($"Classification must be one of: {string.Join(", ", AssetCodes.Classifications)}.").WithErrorCode("INVALID_CLASSIFICATION");
        v.RuleFor(x => condition(x)).Must(c => c is null || AssetCodes.Conditions.Contains(c)).WithName("condition")
            .WithMessage($"Condition must be one of: {string.Join(", ", AssetCodes.Conditions)}.").WithErrorCode("INVALID_CONDITION");
        v.RuleFor(x => cost(x)).GreaterThanOrEqualTo(0).When(x => cost(x).HasValue).WithName("purchaseCost").WithErrorCode("INVALID_COST");
        v.RuleFor(x => currency(x)).Matches("^[A-Z]{3}$").When(x => currency(x) is not null).WithName("currencyCode").WithErrorCode("INVALID_CURRENCY");
        v.RuleFor(x => warrantyExpiry(x)).GreaterThanOrEqualTo(x => warrantyStart(x)).When(x => warrantyStart(x).HasValue && warrantyExpiry(x).HasValue)
            .WithName("warrantyExpiry").WithMessage("Warranty must end on or after it starts.").WithErrorCode("INVALID_WARRANTY");
    }
}

public sealed class RegisterAssetRequestValidator : AbstractValidator<RegisterAssetRequest>
{
    public RegisterAssetRequestValidator()
    {
        AssetRules.Common(this, x => x.Name, x => x.TypeCode, x => x.Classification, x => x.Condition, x => x.PurchaseCost, x => x.WarrantyStart, x => x.WarrantyExpiry, x => x.CurrencyCode);
        RuleFor(x => x.AssetTag).Must(t => string.IsNullOrWhiteSpace(t) || AssetCodes.TryTag(t, out _)).WithMessage("Asset tags use capital letters, digits and . _ / - (up to 60).").WithErrorCode("INVALID_ASSET_TAG");
        RuleFor(x => x.SerialNumber).MaximumLength(100).WithErrorCode("INVALID_SERIAL");
        RuleFor(x => x.Manufacturer).MaximumLength(100).WithErrorCode("INVALID_MANUFACTURER");
        RuleFor(x => x.Model).MaximumLength(100).WithErrorCode("INVALID_MODEL");
        RuleFor(x => x.Description).MaximumLength(1000).WithErrorCode("INVALID_DESCRIPTION");
        RuleFor(x => x.PurchaseDate).LessThanOrEqualTo(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1))).When(x => x.PurchaseDate.HasValue).WithMessage("The purchase date cannot be in the future.").WithErrorCode("FUTURE_DATE");
        RuleFor(x => x.CustomFields).Must(j => j is null || j.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Null).WithMessage("Custom fields must be an object.").WithErrorCode("INVALID_EXTRA_FIELDS");
    }
}

public sealed class UpdateAssetRequestValidator : AbstractValidator<UpdateAssetRequest>
{
    public UpdateAssetRequestValidator()
    {
        AssetRules.Common(this, x => x.Name, x => x.TypeCode, x => x.Classification, x => x.Condition, x => x.PurchaseCost, x => x.WarrantyStart, x => x.WarrantyExpiry, x => x.CurrencyCode);
        RuleFor(x => x.SerialNumber).MaximumLength(100).WithErrorCode("INVALID_SERIAL");
        RuleFor(x => x.Description).MaximumLength(1000).WithErrorCode("INVALID_DESCRIPTION");
        RuleFor(x => x.CustomFields).Must(j => j is null || j.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Null).WithMessage("Custom fields must be an object.").WithErrorCode("INVALID_EXTRA_FIELDS");
    }
}

public sealed class MoveAssetRequestValidator : AbstractValidator<MoveAssetRequest>
{
    public MoveAssetRequestValidator()
    {
        RuleFor(x => x.UserName).MaximumLength(100).WithErrorCode("UNKNOWN_USER");
        RuleFor(x => x.Remarks).MaximumLength(500).WithErrorCode("INVALID_REMARKS");
        RuleFor(x => x.Condition).Must(c => c is null || AssetCodes.Conditions.Contains(c)).WithErrorCode("INVALID_CONDITION");
        RuleFor(x => x.DisposalValue).GreaterThanOrEqualTo(0).When(x => x.DisposalValue.HasValue).WithErrorCode("INVALID_DISPOSAL_VALUE");
    }
}
