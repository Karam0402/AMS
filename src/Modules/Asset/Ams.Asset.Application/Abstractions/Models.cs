using System.Text.Json.Serialization;

namespace Ams.Asset.Application.Abstractions;

public sealed class CategoryItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public string? ParentCode { get; init; }
    public int Depth { get; init; }
    public int? UsefulLifeMonths { get; init; }
    public string? Description { get; init; }
    public bool IsActive { get; init; }
    public long AssetCount { get; init; }
    public string? ChangedBy { get; init; }
    public DateTime? ChangedAt { get; init; }
    /// <summary>The row version as SQL Server returns it; clients see <see cref="RowVersion"/>.</summary>
    [JsonIgnore]
    public byte[] RowVer { get; init; } = [];

    public string RowVersion => Ams.SharedKernel.Api.RowVersion.Encode(RowVer);
}

public sealed class AssetTypeItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string CategoryCode { get; init; }
    public required string CategoryName { get; init; }
    public string? FormCode { get; init; }
    public string? Description { get; init; }
    public bool IsActive { get; init; }
    public long AssetCount { get; init; }
    /// <summary>The row version as SQL Server returns it; clients see <see cref="RowVersion"/>.</summary>
    [JsonIgnore]
    public byte[] RowVer { get; init; } = [];

    public string RowVersion => Ams.SharedKernel.Api.RowVersion.Encode(RowVer);
}

public sealed class VendorItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public string? ContactName { get; init; }
    public string? Email { get; init; }
    public string? Phone { get; init; }
    public string? TaxNumber { get; init; }
    public string? RegistrationNo2 { get; init; }
    public string? RegistrationNo3 { get; init; }
    public string? AddressLine1 { get; init; }
    public string? AddressLine2 { get; init; }
    public string? City { get; init; }
    public string? State { get; init; }
    public string? PostalCode { get; init; }
    public string? Country { get; init; }
    public byte? Rating { get; init; }
    public bool IsCustomer { get; init; }
    public bool ShowInTicketReportedBy { get; init; }
    public bool CreateUser { get; init; }
    public decimal? Amount { get; init; }
    public string? LocationCode { get; init; }
    public string? LocationName { get; init; }
    public string? Notes { get; init; }
    public bool IsActive { get; init; }
    public long AssetCount { get; init; }
    public string? ChangedBy { get; init; }
    public DateTime? ChangedAt { get; init; }
    /// <summary>The row version as SQL Server returns it; clients see <see cref="RowVersion"/>.</summary>
    [JsonIgnore]
    public byte[] RowVer { get; init; } = [];

    public string RowVersion => Ams.SharedKernel.Api.RowVersion.Encode(RowVer);
}

public sealed class AssetListItem
{
    public required string AssetTag { get; init; }
    public required string Name { get; init; }
    public required string CategoryName { get; init; }
    public string? TypeName { get; init; }
    public string? SerialNumber { get; init; }
    public required string Status { get; init; }
    public string? StatusCode { get; init; }
    public string? StatusName { get; init; }
    public string? StatusTypeCode { get; init; }
    public required string Condition { get; init; }
    public string? BrandName { get; init; }
    public string? ModelName { get; init; }
    public string? VendorName { get; init; }
    public string? CurrencyCode { get; init; }
    public string? LocationCode { get; init; }
    public string? LocationName { get; init; }
    public string? DepartmentName { get; init; }
    public string? AssignedUserDisplayName { get; init; }
    public DateTime? WarrantyExpiry { get; init; }
    public decimal? PurchaseCost { get; init; }
    public DateTime CreatedAt { get; init; }
}

public sealed class AssetDetails
{
    public required string AssetTag { get; init; }
    public required string Name { get; init; }
    public required string CategoryCode { get; init; }
    public required string CategoryName { get; init; }
    public string? TypeCode { get; init; }
    public string? TypeName { get; init; }
    public required string Classification { get; init; }
    public string? SerialNumber { get; init; }
    public string? Manufacturer { get; init; }
    public string? Model { get; init; }
    public string? Description { get; init; }
    public required string Status { get; init; }
    public string? StatusCode { get; init; }
    public string? StatusName { get; init; }
    public string? StatusTypeCode { get; init; }
    public required string Condition { get; init; }
    public string? LocationCode { get; init; }
    public string? LocationName { get; init; }
    public string? DepartmentCode { get; init; }
    public string? DepartmentName { get; init; }
    public string? AssignedUserName { get; init; }
    public string? AssignedUserDisplayName { get; init; }
    public DateTime? AssignedAt { get; init; }
    public string? VendorCode { get; init; }
    public string? VendorName { get; init; }
    public DateTime? PurchaseDate { get; init; }
    public decimal? PurchaseCost { get; init; }
    public string? CurrencyCode { get; init; }
    public string? InvoiceNumber { get; init; }
    public string? PurchaseOrderNo { get; init; }
    public DateTime? WarrantyStart { get; init; }
    public DateTime? WarrantyExpiry { get; init; }
    public string? WarrantyNotes { get; init; }
    public string? ExtraJson { get; init; }
    public string? FormCode { get; init; }
    public int? FormVersionNo { get; init; }
    public string? BrandCode { get; init; }
    public string? BrandName { get; init; }
    public string? ModelCode { get; init; }
    public string? ModelName { get; init; }
    public decimal? Latitude { get; init; }
    public decimal? Longitude { get; init; }
    public string? CwipInvoiceId { get; init; }
    public DateTime? InvoiceDate { get; init; }
    public decimal? CapitalizationPrice { get; init; }
    public DateTime? CapitalizationDate { get; init; }
    public DateTime? EndOfLife { get; init; }
    public decimal? DepreciationPercent { get; init; }
    public decimal? AccumulatedDepreciation { get; init; }
    public decimal? ScrapValue { get; init; }
    public decimal? IncomeTaxDepreciationPercent { get; init; }
    public string? Remarks { get; init; }
    public string? WarrantyVendorCode { get; init; }
    public string? WarrantyVendorName { get; init; }
    public string? AmcVendorCode { get; init; }
    public string? AmcVendorName { get; init; }
    public DateTime? AmcStart { get; init; }
    public DateTime? AmcEnd { get; init; }
    public DateTime? InsuranceStart { get; init; }
    public DateTime? InsuranceEnd { get; init; }
    public string? ParentAssetTag { get; init; }
    public string? ParentAssetName { get; init; }
    /// <summary>The linked (child) assets: [{ assetTag, name }].</summary>
    public string? LinkedAssetsJson { get; init; }
    /// <summary>The asset photo: its newest Image document, downloaded from /asset/assets/{tag}/documents/{id}.</summary>
    public Guid? ImageDocumentId { get; init; }
    public DateTime? DisposedAt { get; init; }
    public string? DisposalMethod { get; init; }
    public decimal? DisposalValue { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? ModifiedAt { get; init; }
    /// <summary>The row version as SQL Server returns it; clients see <see cref="RowVersion"/>.</summary>
    [JsonIgnore]
    public byte[] RowVer { get; init; } = [];

    public string RowVersion => Ams.SharedKernel.Api.RowVersion.Encode(RowVer);

    /// <summary>Lifecycle steps the asset allows now (Allocate, Return, Transfer, StatusChange, Dispose).</summary>
    public IReadOnlyList<string> AllowedActions { get; set; } = [];

    /// <summary>Statuses a StatusChange may go to now.</summary>
    public IReadOnlyList<string> StatusTargets { get; set; } = [];
}

/// <summary>An active user an asset can be given to.</summary>
public sealed class AssigneeItem
{
    public required string UserName { get; init; }
    public required string DisplayName { get; init; }
}

public sealed class MovementItem
{
    public long MovementId { get; init; }
    public required string MovementType { get; init; }
    public DateTime EffectiveDate { get; init; }
    public string? FromStatus { get; init; }
    public required string ToStatus { get; init; }
    public string? FromLocationName { get; init; }
    public string? ToLocationName { get; init; }
    public string? FromDepartmentName { get; init; }
    public string? ToDepartmentName { get; init; }
    public string? FromUserName { get; init; }
    public string? ToUserName { get; init; }
    public string? Remarks { get; init; }
    public string? CreatedByName { get; init; }
    public DateTime CreatedAt { get; init; }
    public string? StatusName { get; init; }
    public string? VendorName { get; init; }
    public string? CcNames { get; init; }
}

public sealed record AssetSearch(
    string? Search,
    string? CategoryCode,
    string? TypeCode,
    string? Status,
    string? StatusCode,
    string? LocationCode,
    string? DepartmentCode,
    string? AssignedUserName,
    string? VendorCode,
    int? WarrantyWithinDays,
    string? SortBy);

public sealed record AssetMove(
    string Action,
    string? ToUserName,
    string? ToLocationCode,
    string? ToDepartmentCode,
    string? ToStatus,
    string? Condition,
    DateOnly? EffectiveDate,
    string? Remarks,
    string? DisposalMethod,
    decimal? DisposalValue,
    string? ToStatusCode = null,
    string? VendorCode = null,
    IReadOnlyList<string>? CcUserNames = null);
