/*
  Saves the asset form for an existing asset. Category, status, location, department and user can change here too:
  such a change is recorded as an "Update" movement in the asset history. A discarded status is still set only through
  Change status / Dispose. Asset types and custom fields entered before are kept as they are. Audits changed fields only.
*/
CREATE OR ALTER PROCEDURE Asset.usp_Asset_Update
    @AssetTag                     NVARCHAR(60),
    @Name                         NVARCHAR(200),
    @CategoryCode                 NVARCHAR(50),
    @StatusCode                   NVARCHAR(50) = NULL,
    @LocationCode                 NVARCHAR(50) = NULL,
    @DepartmentCode               NVARCHAR(50) = NULL,
    @AssignedUserName             NVARCHAR(100) = NULL,
    @Latitude                     DECIMAL(9,6) = NULL,
    @Longitude                    DECIMAL(9,6) = NULL,
    @CwipInvoiceId                NVARCHAR(50) = NULL,
    @Condition                    VARCHAR(20) = 'GOOD',
    @BrandCode                    NVARCHAR(50) = NULL,
    @ModelCode                    NVARCHAR(50) = NULL,
    @SerialNumber                 NVARCHAR(100) = NULL,
    @Description                  NVARCHAR(1000) = NULL,
    @LinkedAssetTags              NVARCHAR(MAX) = NULL,
    @VendorCode                   NVARCHAR(50) = NULL,
    @PurchaseOrderNo              NVARCHAR(50) = NULL,
    @InvoiceNumber                NVARCHAR(50) = NULL,
    @InvoiceDate                  DATE = NULL,
    @PurchaseDate                 DATE = NULL,
    @PurchaseCost                 DECIMAL(18,2) = NULL,
    @CapitalizationPrice          DECIMAL(18,2) = NULL,
    @CapitalizationDate           DATE = NULL,
    @EndOfLife                    DATE = NULL,
    @DepreciationPercent          DECIMAL(5,2) = NULL,
    @AccumulatedDepreciation      DECIMAL(18,2) = NULL,
    @ScrapValue                   DECIMAL(18,2) = NULL,
    @IncomeTaxDepreciationPercent DECIMAL(5,2) = NULL,
    @Remarks                      NVARCHAR(500) = NULL,
    @WarrantyVendorCode           NVARCHAR(50) = NULL,
    @AmcVendorCode                NVARCHAR(50) = NULL,
    @WarrantyStart                DATE = NULL,
    @WarrantyExpiry               DATE = NULL,
    @AmcStart                     DATE = NULL,
    @AmcEnd                       DATE = NULL,
    @InsuranceStart               DATE = NULL,
    @InsuranceEnd                 DATE = NULL,
    @ExpectedRowVer               BINARY(8) = NULL,
    @TenantId                     INT,
    @UserId                       BIGINT,
    @CorrelationId                VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    BEGIN TRANSACTION;
    DECLARE @Id BIGINT, @RowVer BINARY(8), @OldLifecycle VARCHAR(20), @OldStatusId INT, @OldLocationId INT, @OldDepartmentId INT, @OldUserId BIGINT, @OldJson NVARCHAR(MAX), @OldCondition VARCHAR(20);
    SELECT @Id = a.AssetId, @RowVer = a.RowVer, @OldLifecycle = a.Status, @OldStatusId = a.StatusId, @OldLocationId = a.LocationId,
           @OldDepartmentId = a.DepartmentId, @OldUserId = a.AssignedUserId, @OldCondition = a.Condition
    FROM Asset.Asset a WITH (UPDLOCK, HOLDLOCK)
    WHERE a.TenantId = @TenantId AND a.AssetTag = @AssetTag AND a.IsDeleted = 0;
    IF @Id IS NULL THROW 51401, 'ASSET_NOT_FOUND|The asset does not exist.', 1;
    IF @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52406, 'ASSET_CHANGED|Someone else changed this asset. Reload and try again.', 1;
    IF @OldLifecycle = 'Disposed' THROW 52407, 'ASSET_DISPOSED|A disposed asset cannot be changed.', 1;
    SET @Condition = ISNULL(@Condition, @OldCondition);
    EXEC Core.usp_Condition_Check @Condition = @Condition, @Current = @OldCondition, @TenantId = @TenantId, @UserId = @UserId;
    IF @SerialNumber IS NOT NULL AND EXISTS (SELECT 1 FROM Asset.Asset WHERE TenantId = @TenantId AND SerialNumber = @SerialNumber AND IsDeleted = 0 AND AssetId <> @Id)
        THROW 52404, 'DUPLICATE_SERIAL|Another asset already has this serial number.', 1;

    DECLARE @CategoryId INT, @StatusId INT, @StatusTypeId TINYINT, @LocationId INT, @DepartmentId INT, @AssignedUserId BIGINT,
            @BrandId INT, @BrandName NVARCHAR(200), @ModelId INT, @ModelName NVARCHAR(200), @VendorId INT, @WarrantyVendorId INT, @AmcVendorId INT;
    EXEC Asset.usp_Asset_ResolveRefs @TenantId = @TenantId, @UserId = @UserId, @CategoryCode = @CategoryCode, @StatusCode = @StatusCode,
         @LocationCode = @LocationCode, @DepartmentCode = @DepartmentCode, @AssignedUserName = @AssignedUserName, @BrandCode = @BrandCode,
         @ModelCode = @ModelCode, @VendorCode = @VendorCode, @WarrantyVendorCode = @WarrantyVendorCode, @AmcVendorCode = @AmcVendorCode,
         @CurrentStatusId = @OldStatusId, @CurrentUserId = @OldUserId,
         @CategoryId = @CategoryId OUTPUT, @StatusId = @StatusId OUTPUT, @StatusTypeId = @StatusTypeId OUTPUT, @LocationId = @LocationId OUTPUT,
         @DepartmentId = @DepartmentId OUTPUT, @AssignedUserId = @AssignedUserId OUTPUT, @BrandId = @BrandId OUTPUT, @BrandName = @BrandName OUTPUT,
         @ModelId = @ModelId OUTPUT, @ModelName = @ModelName OUTPUT, @VendorId = @VendorId OUTPUT, @WarrantyVendorId = @WarrantyVendorId OUTPUT,
         @AmcVendorId = @AmcVendorId OUTPUT;
    DECLARE @Lifecycle VARCHAR(20) = CASE WHEN @StatusId = @OldStatusId THEN @OldLifecycle ELSE Asset.fn_LifecycleOfStatus(@StatusId) END;

    SET @OldJson = (SELECT TOP (1) a.Name AS name, c.Code AS categoryCode, s.Code AS statusCode, l.Code AS locationCode, d.Code AS departmentCode,
                           u.UserName AS assignedTo, a.Latitude AS latitude, a.Longitude AS longitude, a.CwipInvoiceId AS cwipInvoiceId, a.Condition AS condition,
                           b.Code AS brandCode, m.Code AS modelCode, a.SerialNumber AS serialNumber, a.Description AS description,
                           v.Code AS vendorCode, a.PurchaseOrderNo AS purchaseOrderNo, a.InvoiceNumber AS invoiceNumber, a.InvoiceDate AS invoiceDate,
                           a.PurchaseDate AS purchaseDate, a.PurchaseCost AS purchaseCost, a.CapitalizationPrice AS capitalizationPrice,
                           a.CapitalizationDate AS capitalizationDate, a.EndOfLife AS endOfLife, a.DepreciationPercent AS depreciationPercent,
                           a.AccumulatedDepreciation AS accumulatedDepreciation, a.ScrapValue AS scrapValue,
                           a.IncomeTaxDepreciationPercent AS incomeTaxDepreciationPercent, a.Remarks AS remarks, wv.Code AS warrantyVendorCode,
                           av.Code AS amcVendorCode, a.WarrantyStart AS warrantyStart, a.WarrantyExpiry AS warrantyExpiry, a.AmcStart AS amcStart,
                           a.AmcEnd AS amcEnd, a.InsuranceStart AS insuranceStart, a.InsuranceEnd AS insuranceEnd
                    FROM Asset.Asset a
                    INNER JOIN Core.Category c ON c.CategoryId = a.CategoryId
                    LEFT JOIN Core.Status s ON s.StatusId = a.StatusId
                    LEFT JOIN Core.Location l ON l.LocationId = a.LocationId
                    LEFT JOIN Core.Department d ON d.DepartmentId = a.DepartmentId
                    LEFT JOIN Security.UserAccount u ON u.UserId = a.AssignedUserId
                    LEFT JOIN Core.Brand b ON b.BrandId = a.BrandId
                    LEFT JOIN Core.Model m ON m.ModelId = a.ModelId
                    LEFT JOIN Core.Vendor v ON v.VendorId = a.VendorId
                    LEFT JOIN Core.Vendor wv ON wv.VendorId = a.WarrantyVendorId
                    LEFT JOIN Core.Vendor av ON av.VendorId = a.AmcVendorId
                    WHERE a.AssetId = @Id
                    FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    DECLARE @OldLinked NVARCHAR(MAX) = (SELECT N'[' + STRING_AGG(N'"' + STRING_ESCAPE(AssetTag, 'json') + N'"', N',') WITHIN GROUP (ORDER BY AssetTag) + N']'
                                        FROM Asset.Asset WHERE TenantId = @TenantId AND ParentAssetId = @Id);

    UPDATE Asset.Asset
    SET Name = @Name, CategoryId = @CategoryId, Status = @Lifecycle, StatusId = @StatusId, LocationId = @LocationId, DepartmentId = @DepartmentId,
        AssignedUserId = @AssignedUserId,
        AssignedAt = CASE WHEN @AssignedUserId IS NULL THEN NULL WHEN ISNULL(@OldUserId, -1) <> @AssignedUserId THEN SYSUTCDATETIME() ELSE AssignedAt END,
        Latitude = @Latitude, Longitude = @Longitude, CwipInvoiceId = @CwipInvoiceId, Condition = @Condition, BrandId = @BrandId, Manufacturer = @BrandName,
        ModelId = @ModelId, Model = @ModelName, SerialNumber = @SerialNumber, Description = @Description, VendorId = @VendorId,
        PurchaseOrderNo = @PurchaseOrderNo, InvoiceNumber = @InvoiceNumber, InvoiceDate = @InvoiceDate, PurchaseDate = @PurchaseDate,
        PurchaseCost = @PurchaseCost, CapitalizationPrice = @CapitalizationPrice, CapitalizationDate = @CapitalizationDate, EndOfLife = @EndOfLife,
        DepreciationPercent = @DepreciationPercent, AccumulatedDepreciation = @AccumulatedDepreciation, ScrapValue = @ScrapValue,
        IncomeTaxDepreciationPercent = @IncomeTaxDepreciationPercent, Remarks = @Remarks, WarrantyVendorId = @WarrantyVendorId, AmcVendorId = @AmcVendorId,
        WarrantyStart = @WarrantyStart, WarrantyExpiry = @WarrantyExpiry, AmcStart = @AmcStart, AmcEnd = @AmcEnd, InsuranceStart = @InsuranceStart,
        InsuranceEnd = @InsuranceEnd, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
    WHERE AssetId = @Id;

    EXEC Asset.usp_Asset_SetLinked @TenantId = @TenantId, @AssetId = @Id, @LinkedAssetTags = @LinkedAssetTags;

    IF ISNULL(@OldStatusId, -1) <> @StatusId OR ISNULL(@OldLocationId, -1) <> ISNULL(@LocationId, -1)
       OR ISNULL(@OldDepartmentId, -1) <> ISNULL(@DepartmentId, -1) OR ISNULL(@OldUserId, -1) <> ISNULL(@AssignedUserId, -1)
        INSERT INTO Asset.AssetMovement (TenantId, AssetId, MovementType, EffectiveDate, FromStatus, ToStatus, FromLocationId, ToLocationId,
                                         FromDepartmentId, ToDepartmentId, FromUserId, ToUserId, Remarks, CreatedBy, CorrelationId)
        VALUES (@TenantId, @Id, 'Update', CAST(SYSUTCDATETIME() AS DATE), @OldLifecycle, @Lifecycle, @OldLocationId, @LocationId,
                @OldDepartmentId, @DepartmentId, @OldUserId, @AssignedUserId, ISNULL(@Remarks, N'Changed in the asset form'), @UserId, @CorrelationId);

    DECLARE @NewJson NVARCHAR(MAX) = (SELECT @Name AS name, @CategoryCode AS categoryCode,
        (SELECT Code FROM Core.Status WHERE StatusId = @StatusId) AS statusCode, @LocationCode AS locationCode, @DepartmentCode AS departmentCode,
        (SELECT UserName FROM Security.UserAccount WHERE UserId = @AssignedUserId) AS assignedTo, @Latitude AS latitude, @Longitude AS longitude,
        @CwipInvoiceId AS cwipInvoiceId, @Condition AS condition, @BrandCode AS brandCode, @ModelCode AS modelCode, @SerialNumber AS serialNumber,
        @Description AS description, @VendorCode AS vendorCode, @PurchaseOrderNo AS purchaseOrderNo, @InvoiceNumber AS invoiceNumber,
        @InvoiceDate AS invoiceDate, @PurchaseDate AS purchaseDate, @PurchaseCost AS purchaseCost, @CapitalizationPrice AS capitalizationPrice,
        @CapitalizationDate AS capitalizationDate, @EndOfLife AS endOfLife, @DepreciationPercent AS depreciationPercent,
        @AccumulatedDepreciation AS accumulatedDepreciation, @ScrapValue AS scrapValue, @IncomeTaxDepreciationPercent AS incomeTaxDepreciationPercent,
        @Remarks AS remarks, @WarrantyVendorCode AS warrantyVendorCode, @AmcVendorCode AS amcVendorCode, @WarrantyStart AS warrantyStart,
        @WarrantyExpiry AS warrantyExpiry, @AmcStart AS amcStart, @AmcEnd AS amcEnd, @InsuranceStart AS insuranceStart, @InsuranceEnd AS insuranceEnd
        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    DECLARE @NewLinked NVARCHAR(MAX) = (SELECT N'[' + STRING_AGG(N'"' + STRING_ESCAPE(AssetTag, 'json') + N'"', N',') WITHIN GROUP (ORDER BY AssetTag) + N']'
                                        FROM Asset.Asset WHERE TenantId = @TenantId AND ParentAssetId = @Id);
    SET @OldJson = JSON_MODIFY(@OldJson, '$.linkedAssets', JSON_QUERY(ISNULL(@OldLinked, N'[]')));
    SET @NewJson = JSON_MODIFY(@NewJson, '$.linkedAssets', JSON_QUERY(ISNULL(@NewLinked, N'[]')));

    DECLARE @Changed NVARCHAR(MAX) = (
        SELECT N'[' + STRING_AGG(N'"' + STRING_ESCAPE(n.[key], 'json') + N'"', N',') + N']'
        FROM OPENJSON(@NewJson) n
        LEFT JOIN OPENJSON(@OldJson) o ON o.[key] = n.[key]
        WHERE ISNULL(o.value, N'~') <> ISNULL(n.value, N'~'));

    IF @Changed IS NOT NULL
        EXEC Logging.usp_BusinessAudit_Insert @Module = N'Asset', @EntityType = N'Asset', @EntityId = @AssetTag, @Action = 'Update',
             @ChangedFields = @Changed, @OldValues = @OldJson, @NewValues = @NewJson, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT CAST(CASE WHEN @Changed IS NULL THEN 0 ELSE 1 END AS BIT) AS Changed;
END;
GO
