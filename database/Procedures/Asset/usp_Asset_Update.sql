/* Edits an asset's details (not its status or placement, which change through movements). Audits changed fields only. */
CREATE OR ALTER PROCEDURE Asset.usp_Asset_Update
    @AssetTag         NVARCHAR(60),
    @Name             NVARCHAR(200),
    @TypeCode         NVARCHAR(50),
    @Classification   NVARCHAR(30) = N'Fixed',
    @SerialNumber     NVARCHAR(100) = NULL,
    @Manufacturer     NVARCHAR(100) = NULL,
    @Model            NVARCHAR(100) = NULL,
    @Description      NVARCHAR(1000) = NULL,
    @Condition        VARCHAR(20) = 'Good',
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
    @ExpectedRowVer   BINARY(8) = NULL,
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

    DECLARE @TypeId INT, @CategoryId INT, @FormCode NVARCHAR(30);
    SELECT @TypeId = AssetTypeId, @CategoryId = CategoryId, @FormCode = FormCode FROM Asset.AssetType WHERE TenantId = @TenantId AND Code = @TypeCode;
    IF @TypeId IS NULL THROW 50411, 'UNKNOWN_ASSET_TYPE|The asset type does not exist.', 1;
    DECLARE @VendorId INT = NULL;
    IF @VendorCode IS NOT NULL
    BEGIN
        SET @VendorId = (SELECT VendorId FROM Asset.Vendor WHERE TenantId = @TenantId AND Code = @VendorCode);
        IF @VendorId IS NULL THROW 50415, 'UNKNOWN_VENDOR|The vendor does not exist.', 1;
    END;

    BEGIN TRANSACTION;
    DECLARE @Id BIGINT, @RowVer BINARY(8), @Status VARCHAR(20), @OldJson NVARCHAR(MAX), @OldFormVersion INT, @OldFormCode NVARCHAR(30);
    SELECT @Id = a.AssetId, @RowVer = a.RowVer, @Status = a.Status, @OldFormVersion = a.FormVersionNo, @OldFormCode = a.FormCode,
           @OldJson = (SELECT a.Name AS name, t.Code AS typeCode, a.Classification AS classification, a.SerialNumber AS serialNumber,
                              a.Manufacturer AS manufacturer, a.Model AS model, a.Description AS description, a.Condition AS condition,
                              v.Code AS vendorCode, a.PurchaseDate AS purchaseDate, a.PurchaseCost AS purchaseCost, a.CurrencyCode AS currencyCode,
                              a.InvoiceNumber AS invoiceNumber, a.PurchaseOrderNo AS purchaseOrderNo, a.WarrantyStart AS warrantyStart,
                              a.WarrantyExpiry AS warrantyExpiry, a.WarrantyNotes AS warrantyNotes, JSON_QUERY(a.ExtraJson) AS customFields
                       FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES)
    FROM Asset.Asset a WITH (UPDLOCK, HOLDLOCK)
    INNER JOIN Asset.AssetType t ON t.AssetTypeId = a.AssetTypeId
    LEFT JOIN Asset.Vendor v ON v.VendorId = a.VendorId
    WHERE a.TenantId = @TenantId AND a.AssetTag = @AssetTag AND a.IsDeleted = 0;
    IF @Id IS NULL THROW 51401, 'ASSET_NOT_FOUND|The asset does not exist.', 1;
    IF @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52406, 'ASSET_CHANGED|Someone else changed this asset. Reload and try again.', 1;
    IF @Status = 'Disposed' THROW 52407, 'ASSET_DISPOSED|A disposed asset cannot be changed.', 1;
    IF @SerialNumber IS NOT NULL AND EXISTS (SELECT 1 FROM Asset.Asset WHERE TenantId = @TenantId AND SerialNumber = @SerialNumber AND IsDeleted = 0 AND AssetId <> @Id)
        THROW 52404, 'DUPLICATE_SERIAL|Another asset already has this serial number.', 1;

    -- Custom fields keep the form version they were entered against, unless the type or its form changed.
    DECLARE @FormVersionNo INT = CASE WHEN @FormCode IS NULL THEN NULL
        WHEN @FormCode = @OldFormCode AND @OldFormVersion IS NOT NULL THEN @OldFormVersion
        ELSE (SELECT PublishedVersionNo FROM Configuration.Form WHERE TenantId = @TenantId AND Code = @FormCode) END;

    UPDATE Asset.Asset
    SET Name = @Name, AssetTypeId = @TypeId, CategoryId = @CategoryId, Classification = @Classification, SerialNumber = @SerialNumber,
        Manufacturer = @Manufacturer, Model = @Model, Description = @Description, Condition = @Condition, VendorId = @VendorId,
        PurchaseDate = @PurchaseDate, PurchaseCost = @PurchaseCost, CurrencyCode = @CurrencyCode, InvoiceNumber = @InvoiceNumber,
        PurchaseOrderNo = @PurchaseOrderNo, WarrantyStart = @WarrantyStart, WarrantyExpiry = @WarrantyExpiry, WarrantyNotes = @WarrantyNotes,
        ExtraJson = @ExtraJson, FormCode = @FormCode, FormVersionNo = @FormVersionNo, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
    WHERE AssetId = @Id;

    DECLARE @NewJson NVARCHAR(MAX) = (SELECT @Name AS name, @TypeCode AS typeCode, @Classification AS classification, @SerialNumber AS serialNumber,
        @Manufacturer AS manufacturer, @Model AS model, @Description AS description, @Condition AS condition, @VendorCode AS vendorCode,
        @PurchaseDate AS purchaseDate, @PurchaseCost AS purchaseCost, @CurrencyCode AS currencyCode, @InvoiceNumber AS invoiceNumber,
        @PurchaseOrderNo AS purchaseOrderNo, @WarrantyStart AS warrantyStart, @WarrantyExpiry AS warrantyExpiry, @WarrantyNotes AS warrantyNotes,
        JSON_QUERY(@ExtraJson) AS customFields FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);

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
