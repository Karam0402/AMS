/*
  Registers a new asset from the asset form. The asset code comes from the tenant's ASSET number sequence (created on
  first use as AST-{N}, 6 digits) unless one is given. Category, status, location, department, user, brand, model and
  vendors are master codes. The status decides the lifecycle state (In store, Allocated ...). Returns AssetTag.
*/
CREATE OR ALTER PROCEDURE Asset.usp_Asset_Register
    @AssetTag                     NVARCHAR(60) = NULL,
    @Name                         NVARCHAR(200),
    @CategoryCode                 NVARCHAR(50),
    @StatusCode                   NVARCHAR(50) = NULL,
    @LocationCode                 NVARCHAR(50) = NULL,
    @DepartmentCode               NVARCHAR(50) = NULL,
    @AssignedUserName             NVARCHAR(100) = NULL,
    @Latitude                     DECIMAL(9,6) = NULL,
    @Longitude                    DECIMAL(9,6) = NULL,
    @CwipInvoiceId                NVARCHAR(50) = NULL,
    @Condition                    VARCHAR(20) = 'NEW',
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
    @TenantId                     INT,
    @UserId                       BIGINT,
    @CorrelationId                VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @CategoryId INT, @StatusId INT, @StatusTypeId TINYINT, @LocationId INT, @DepartmentId INT, @AssignedUserId BIGINT,
            @BrandId INT, @BrandName NVARCHAR(200), @ModelId INT, @ModelName NVARCHAR(200), @VendorId INT, @WarrantyVendorId INT, @AmcVendorId INT;
    EXEC Asset.usp_Asset_ResolveRefs @TenantId = @TenantId, @UserId = @UserId, @CategoryCode = @CategoryCode, @StatusCode = @StatusCode,
         @LocationCode = @LocationCode, @DepartmentCode = @DepartmentCode, @AssignedUserName = @AssignedUserName, @BrandCode = @BrandCode,
         @ModelCode = @ModelCode, @VendorCode = @VendorCode, @WarrantyVendorCode = @WarrantyVendorCode, @AmcVendorCode = @AmcVendorCode,
         @CategoryId = @CategoryId OUTPUT, @StatusId = @StatusId OUTPUT, @StatusTypeId = @StatusTypeId OUTPUT, @LocationId = @LocationId OUTPUT,
         @DepartmentId = @DepartmentId OUTPUT, @AssignedUserId = @AssignedUserId OUTPUT, @BrandId = @BrandId OUTPUT, @BrandName = @BrandName OUTPUT,
         @ModelId = @ModelId OUTPUT, @ModelName = @ModelName OUTPUT, @VendorId = @VendorId OUTPUT, @WarrantyVendorId = @WarrantyVendorId OUTPUT,
         @AmcVendorId = @AmcVendorId OUTPUT;
    SET @Condition = ISNULL(@Condition, 'NEW');
    EXEC Core.usp_Condition_Check @Condition = @Condition, @TenantId = @TenantId, @UserId = @UserId;
    DECLARE @Lifecycle VARCHAR(20) = Asset.fn_LifecycleOfStatus(@StatusId);
    -- The registering user's own currency when set, otherwise the organisation's.
    DECLARE @Currency CHAR(3) = COALESCE((SELECT CurrencyCode FROM Security.UserAccount WHERE UserId = @UserId AND TenantId = @TenantId),
                                       (SELECT CurrencyCode FROM Core.TenantSetting WHERE TenantId = @TenantId),
                                       (SELECT DefaultCurrency FROM Core.Tenant WHERE TenantId = @TenantId));

    IF @SerialNumber IS NOT NULL AND EXISTS (SELECT 1 FROM Asset.Asset WHERE TenantId = @TenantId AND SerialNumber = @SerialNumber AND IsDeleted = 0)
        THROW 52404, 'DUPLICATE_SERIAL|Another asset already has this serial number.', 1;

    BEGIN TRANSACTION;
    IF @AssetTag IS NULL
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM Core.NumberSequence WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND SequenceKey = N'ASSET')
            INSERT INTO Core.NumberSequence (TenantId, SequenceKey, Pattern, Padding) VALUES (@TenantId, N'ASSET', N'AST-{N}', 6);
        DECLARE @Number TABLE (FormattedNumber NVARCHAR(100), SequenceValue BIGINT);
        INSERT INTO @Number EXEC Core.usp_NumberSequence_Next @SequenceKey = N'ASSET', @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
        SET @AssetTag = (SELECT TOP (1) LEFT(FormattedNumber, 60) FROM @Number);
    END;
    IF EXISTS (SELECT 1 FROM Asset.Asset WHERE TenantId = @TenantId AND AssetTag = @AssetTag)
        THROW 52405, 'DUPLICATE_ASSET_TAG|An asset with this tag already exists.', 1;

    INSERT INTO Asset.Asset (TenantId, AssetTag, Name, CategoryId, AssetTypeId, SerialNumber, Manufacturer, Model, Description, Status, StatusId, Condition,
                             LocationId, DepartmentId, AssignedUserId, AssignedAt, VendorId, PurchaseDate, PurchaseCost, CurrencyCode, InvoiceNumber,
                             PurchaseOrderNo, InvoiceDate, WarrantyStart, WarrantyExpiry, BrandId, ModelId, Latitude, Longitude, CwipInvoiceId,
                             CapitalizationPrice, CapitalizationDate, EndOfLife, DepreciationPercent, AccumulatedDepreciation, ScrapValue,
                             IncomeTaxDepreciationPercent, Remarks, WarrantyVendorId, AmcVendorId, AmcStart, AmcEnd, InsuranceStart, InsuranceEnd, CreatedBy)
    VALUES (@TenantId, @AssetTag, @Name, @CategoryId, NULL, @SerialNumber, @BrandName, @ModelName, @Description, @Lifecycle, @StatusId, @Condition,
            @LocationId, @DepartmentId, @AssignedUserId, CASE WHEN @AssignedUserId IS NULL THEN NULL ELSE SYSUTCDATETIME() END, @VendorId,
            @PurchaseDate, @PurchaseCost, @Currency, @InvoiceNumber, @PurchaseOrderNo, @InvoiceDate, @WarrantyStart, @WarrantyExpiry, @BrandId, @ModelId,
            @Latitude, @Longitude, @CwipInvoiceId, @CapitalizationPrice, @CapitalizationDate, @EndOfLife, @DepreciationPercent, @AccumulatedDepreciation,
            @ScrapValue, @IncomeTaxDepreciationPercent, @Remarks, @WarrantyVendorId, @AmcVendorId, @AmcStart, @AmcEnd, @InsuranceStart, @InsuranceEnd, @UserId);
    DECLARE @AssetId BIGINT = SCOPE_IDENTITY();

    EXEC Asset.usp_Asset_SetLinked @TenantId = @TenantId, @AssetId = @AssetId, @LinkedAssetTags = @LinkedAssetTags;

    INSERT INTO Asset.AssetMovement (TenantId, AssetId, MovementType, EffectiveDate, ToStatus, ToLocationId, ToDepartmentId, ToUserId, Remarks, CreatedBy, CorrelationId)
    VALUES (@TenantId, @AssetId, 'Register', CAST(SYSUTCDATETIME() AS DATE), @Lifecycle, @LocationId, @DepartmentId, @AssignedUserId,
            ISNULL(@Remarks, N'Registered'), @UserId, @CorrelationId);

    DECLARE @New NVARCHAR(MAX) = (SELECT @Name AS name, @CategoryCode AS categoryCode, @StatusCode AS statusCode, @LocationCode AS locationCode,
        @DepartmentCode AS departmentCode, @AssignedUserName AS assignedTo, @SerialNumber AS serialNumber, @BrandCode AS brandCode, @ModelCode AS modelCode,
        @VendorCode AS vendorCode, @PurchaseDate AS purchaseDate, @PurchaseCost AS purchaseCost, @CapitalizationPrice AS capitalizationPrice,
        @WarrantyExpiry AS warrantyExpiry, JSON_QUERY(@LinkedAssetTags) AS linkedAssets FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Asset', @EntityType = N'Asset', @EntityId = @AssetTag, @Action = 'Create',
         @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT @AssetTag AS AssetTag;
END;
GO
