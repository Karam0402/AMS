/* One asset by tag, with the names behind every code. */
CREATE OR ALTER PROCEDURE Asset.usp_Asset_Get
    @AssetTag       NVARCHAR(60),
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT a.AssetTag, a.Name, c.Code AS CategoryCode, c.Name AS CategoryName, t.Code AS TypeCode, t.Name AS TypeName, a.Classification,
           a.SerialNumber, a.Manufacturer, a.Model, a.Description, a.Status, a.Condition,
           l.Code AS LocationCode, l.Name AS LocationName, d.Code AS DepartmentCode, d.Name AS DepartmentName,
           u.UserName AS AssignedUserName, u.DisplayName AS AssignedUserDisplayName, a.AssignedAt,
           v.Code AS VendorCode, v.Name AS VendorName, a.PurchaseDate, a.PurchaseCost, a.CurrencyCode, a.InvoiceNumber, a.PurchaseOrderNo,
           a.WarrantyStart, a.WarrantyExpiry, a.WarrantyNotes, a.ExtraJson, a.FormCode, a.FormVersionNo,
           a.DisposedAt, a.DisposalMethod, a.DisposalValue, a.CreatedAt, a.ModifiedAt, a.RowVer
    FROM Asset.Asset a
    INNER JOIN Asset.Category c ON c.CategoryId = a.CategoryId
    INNER JOIN Asset.AssetType t ON t.AssetTypeId = a.AssetTypeId
    LEFT JOIN Core.Location l ON l.LocationId = a.LocationId
    LEFT JOIN Core.Department d ON d.DepartmentId = a.DepartmentId
    LEFT JOIN Security.UserAccount u ON u.UserId = a.AssignedUserId
    LEFT JOIN Asset.Vendor v ON v.VendorId = a.VendorId
    WHERE a.TenantId = @TenantId AND a.AssetTag = @AssetTag AND a.IsDeleted = 0;
END;
GO
