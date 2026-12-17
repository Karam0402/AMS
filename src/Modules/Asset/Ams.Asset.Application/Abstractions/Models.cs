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
    public required string TypeName { get; init; }
    public string? SerialNumber { get; init; }
    public required string Status { get; init; }
    public required string Condition { get; init; }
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
    public required string TypeCode { get; init; }
    public required string TypeName { get; init; }
    public required string Classification { get; init; }
    public string? SerialNumber { get; init; }
    public string? Manufacturer { get; init; }
    public string? Model { get; init; }
    public string? Description { get; init; }
    public required string Status { get; init; }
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
}

public sealed record AssetSearch(
    string? Search,
    string? CategoryCode,
    string? TypeCode,
    string? Status,
    string? LocationCode,
    string? DepartmentCode,
    string? AssignedUserName,
    string? VendorCode,
    int? WarrantyWithinDays,
    string? SortBy);

/// <summary>Everything about an asset except its status and placement.</summary>
public sealed record AssetFields(
    string Name,
    string TypeCode,
    string Classification,
    string? SerialNumber,
    string? Manufacturer,
    string? Model,
    string? Description,
    string Condition,
    string? VendorCode,
    DateOnly? PurchaseDate,
    decimal? PurchaseCost,
    string? CurrencyCode,
    string? InvoiceNumber,
    string? PurchaseOrderNo,
    DateOnly? WarrantyStart,
    DateOnly? WarrantyExpiry,
    string? WarrantyNotes,
    string? ExtraJson);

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
    decimal? DisposalValue);
