/*
  Registers a new asset. The asset tag comes from the tenant's ASSET number sequence (created on first use as
  AST-{N}, 6 digits) unless one is given. Category comes from the asset type. Custom fields are stored with the
  published version of the type's form. The asset starts In store. Returns AssetTag.
*/
CREATE OR ALTER PROCEDURE Asset.usp_Asset_Register
    @AssetTag         NVARCHAR(60) = NULL,
    @Name             NVARCHAR(200),
    @TypeCode         NVARCHAR(50),
    @Classification   NVARCHAR(30) = N'Fixed',
    @SerialNumber     NVARCHAR(100) = NULL,
    @Manufacturer     NVARCHAR(100) = NULL,
    @Model            NVARCHAR(100) = NULL,
    @Description      NVARCHAR(1000) = NULL,
    @Condition        VARCHAR(20) = 'New',
    @LocationCode     NVARCHAR(50) = NULL,
    @DepartmentCode   NVARCHAR(50) = NULL,
    @VendorCode       NVARCHAR(50) = NULL,
    @PurchaseDate     DATE = NULL,
    @PurchaseCost     DECIMAL(18,2) = NULL,
    @CurrencyCode     CHAR(3) = NULL,
    @InvoiceNumber    NVARCHAR(50) = NULL,
    @PurchaseOrderNo  NVARCHAR(50) = NULL,
    @WarrantyStart    DATE = NULL,
    @WarrantyExpiry   DATE = NULL,
    @WarrantyNotes    NVARCHAR(500) = NULL,
    @ExtraJson        NVARCHAR(MAX) = NULL,
    @TenantId         INT,
    @UserId           BIGINT,
    @CorrelationId    VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @ExtraJson IS NOT NULL AND (ISJSON(@ExtraJson) = 0 OR LEFT(LTRIM(@ExtraJson), 1) <> N'{')
        THROW 50410, 'INVALID_EXTRA_FIELDS|Custom fields must be a JSON object.', 1;

    DECLARE @TypeId INT, @CategoryId INT, @FormCode NVARCHAR(30), @TypeActive BIT;
    SELECT @TypeId = AssetTypeId, @CategoryId = CategoryId, @FormCode = FormCode, @TypeActive = IsActive
    FROM Asset.AssetType WHERE TenantId = @TenantId AND Code = @TypeCode;
    IF @TypeId IS NULL THROW 50411, 'UNKNOWN_ASSET_TYPE|The asset type does not exist.', 1;
    IF @TypeActive = 0 THROW 50412, 'ASSET_TYPE_INACTIVE|The asset type is inactive.', 1;

    DECLARE @LocationId INT = NULL, @DepartmentId INT = NULL, @VendorId INT = NULL, @FormVersionNo INT = NULL;
    IF @LocationCode IS NOT NULL
    BEGIN
        SET @LocationId = (SELECT LocationId FROM Core.Location WHERE TenantId = @TenantId AND Code = @LocationCode AND IsDeleted = 0 AND IsActive = 1);
        IF @LocationId IS NULL THROW 50413, 'UNKNOWN_LOCATION|The location does not exist or is inactive.', 1;
    END;
    IF @DepartmentCode IS NOT NULL
    BEGIN
        SET @DepartmentId = (SELECT DepartmentId FROM Core.Department WHERE TenantId = @TenantId AND Code = @DepartmentCode AND IsDeleted = 0 AND IsActive = 1);
        IF @DepartmentId IS NULL THROW 50414, 'UNKNOWN_DEPARTMENT|The department does not exist or is inactive.', 1;
    END;
    IF @VendorCode IS NOT NULL
    BEGIN
        SET @VendorId = (SELECT VendorId FROM Asset.Vendor WHERE TenantId = @TenantId AND Code = @VendorCode);
        IF @VendorId IS NULL THROW 50415, 'UNKNOWN_VENDOR|The vendor does not exist.', 1;
    END;
    IF @FormCode IS NOT NULL
        SET @FormVersionNo = (SELECT PublishedVersionNo FROM Configuration.Form WHERE TenantId = @TenantId AND Code = @FormCode);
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

    INSERT INTO Asset.Asset (TenantId, AssetTag, Name, CategoryId, AssetTypeId, Classification, SerialNumber, Manufacturer, Model, Description,
                             Status, Condition, LocationId, DepartmentId, VendorId, PurchaseDate, PurchaseCost, CurrencyCode, InvoiceNumber,
                             PurchaseOrderNo, WarrantyStart, WarrantyExpiry, WarrantyNotes, ExtraJson, FormCode, FormVersionNo, CreatedBy)
    VALUES (@TenantId, @AssetTag, @Name, @CategoryId, @TypeId, @Classification, @SerialNumber, @Manufacturer, @Model, @Description,
            'InStore', @Condition, @LocationId, @DepartmentId, @VendorId, @PurchaseDate, @PurchaseCost, @CurrencyCode, @InvoiceNumber,
            @PurchaseOrderNo, @WarrantyStart, @WarrantyExpiry, @WarrantyNotes, @ExtraJson, @FormCode, @FormVersionNo, @UserId);
    DECLARE @AssetId BIGINT = SCOPE_IDENTITY();

    INSERT INTO Asset.AssetMovement (TenantId, AssetId, MovementType, EffectiveDate, ToStatus, ToLocationId, ToDepartmentId, Remarks, CreatedBy, CorrelationId)
    VALUES (@TenantId, @AssetId, 'Register', CAST(SYSUTCDATETIME() AS DATE), 'InStore', @LocationId, @DepartmentId, N'Registered', @UserId, @CorrelationId);

    DECLARE @New NVARCHAR(MAX) = (SELECT @Name AS name, @TypeCode AS typeCode, @SerialNumber AS serialNumber, @Manufacturer AS manufacturer, @Model AS model,
        @LocationCode AS locationCode, @DepartmentCode AS departmentCode, @VendorCode AS vendorCode, @PurchaseDate AS purchaseDate,
        @PurchaseCost AS purchaseCost, @WarrantyExpiry AS warrantyExpiry, JSON_QUERY(@ExtraJson) AS customFields FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Asset', @EntityType = N'Asset', @EntityId = @AssetTag, @Action = 'Create',
         @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT @AssetTag AS AssetTag;
END;
GO
