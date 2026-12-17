/* One asset by tag, with the names behind every code, its linked (child) assets as JSON and the id of its photo. */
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
           s.Code AS StatusCode, s.Name AS StatusName, st.Code AS StatusTypeCode,
           l.Code AS LocationCode, l.Name AS LocationName, d.Code AS DepartmentCode, d.Name AS DepartmentName,
           u.UserName AS AssignedUserName, u.DisplayName AS AssignedUserDisplayName, a.AssignedAt,
           v.Code AS VendorCode, v.Name AS VendorName, a.PurchaseDate, a.PurchaseCost, a.CurrencyCode, a.InvoiceNumber, a.PurchaseOrderNo,
           a.WarrantyStart, a.WarrantyExpiry, a.WarrantyNotes, a.ExtraJson, a.FormCode, a.FormVersionNo,
           b.Code AS BrandCode, b.Name AS BrandName, m.Code AS ModelCode, m.Name AS ModelName,
           a.Latitude, a.Longitude, a.CwipInvoiceId, a.InvoiceDate, a.CapitalizationPrice, a.CapitalizationDate, a.EndOfLife,
           a.DepreciationPercent, a.AccumulatedDepreciation, a.ScrapValue, a.IncomeTaxDepreciationPercent, a.Remarks,
           wv.Code AS WarrantyVendorCode, wv.Name AS WarrantyVendorName, av.Code AS AmcVendorCode, av.Name AS AmcVendorName,
           a.AmcStart, a.AmcEnd, a.InsuranceStart, a.InsuranceEnd,
           p.AssetTag AS ParentAssetTag, p.Name AS ParentAssetName,
           (SELECT k.AssetTag AS assetTag, k.Name AS name FROM Asset.Asset k
            WHERE k.TenantId = a.TenantId AND k.ParentAssetId = a.AssetId AND k.IsDeleted = 0 ORDER BY k.AssetTag FOR JSON PATH) AS LinkedAssetsJson,
           (SELECT TOP (1) doc.PublicId FROM Core.Document doc
            WHERE doc.TenantId = a.TenantId AND doc.OwnerModule = N'Asset' AND doc.OwnerType = N'Asset' AND doc.OwnerId = a.AssetTag
              AND doc.Category = N'Image' AND doc.IsDeleted = 0 ORDER BY doc.UploadedAt DESC, doc.DocumentId DESC) AS ImageDocumentId,
           a.DisposedAt, a.DisposalMethod, a.DisposalValue, a.CreatedAt, a.ModifiedAt, a.RowVer
    FROM Asset.Asset a
    INNER JOIN Core.Category c ON c.CategoryId = a.CategoryId
    LEFT JOIN Asset.AssetType t ON t.AssetTypeId = a.AssetTypeId
    LEFT JOIN Core.Status s ON s.StatusId = a.StatusId
    LEFT JOIN Core.StatusType st ON st.StatusTypeId = s.StatusTypeId
    LEFT JOIN Core.Location l ON l.LocationId = a.LocationId
    LEFT JOIN Core.Department d ON d.DepartmentId = a.DepartmentId
    LEFT JOIN Security.UserAccount u ON u.UserId = a.AssignedUserId
    LEFT JOIN Core.Vendor v ON v.VendorId = a.VendorId
    LEFT JOIN Core.Vendor wv ON wv.VendorId = a.WarrantyVendorId
    LEFT JOIN Core.Vendor av ON av.VendorId = a.AmcVendorId
    LEFT JOIN Core.Brand b ON b.BrandId = a.BrandId
    LEFT JOIN Core.Model m ON m.ModelId = a.ModelId
    LEFT JOIN Asset.Asset p ON p.AssetId = a.ParentAssetId
    WHERE a.TenantId = @TenantId AND a.AssetTag = @AssetTag AND a.IsDeleted = 0;
END;
GO
