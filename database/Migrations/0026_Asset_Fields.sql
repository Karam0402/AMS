/*
  The asset table follows the new asset form: Asset details, Additional, Purchase, Financial, Allotment and Warranty & AMC.
  - Status, brand, model and the warranty/AMC vendors come from their masters (Core.Status, Core.Brand, Core.Model, Core.Vendor).
    Asset.Asset.Status (the lifecycle state: InStore, Allocated ...) stays and is kept in step with StatusId.
  - New columns: geo location, CWIP invoice, invoice date, the financial block, remarks, AMC and insurance dates, linked assets.
  - Asset types are no longer used: AssetTypeId becomes optional. Existing types and custom fields are kept as they are.
  - The asset photo is the asset's newest document with category Image (Core.Document), so it needs no column here.
  Existing assets get StatusId from their lifecycle state, and BrandId / ModelId where the old text matches a master name.
*/

ALTER TABLE Asset.Asset ALTER COLUMN AssetTypeId INT NULL;
GO

ALTER TABLE Asset.Asset ADD
    StatusId                     INT            NULL,
    BrandId                      INT            NULL,
    ModelId                      INT            NULL,
    ParentAssetId                BIGINT         NULL,
    Latitude                     DECIMAL(9,6)   NULL,
    Longitude                    DECIMAL(9,6)   NULL,
    CwipInvoiceId                NVARCHAR(50)   NULL,
    InvoiceDate                  DATE           NULL,
    CapitalizationPrice          DECIMAL(18,2)  NULL,
    CapitalizationDate           DATE           NULL,
    EndOfLife                    DATE           NULL,
    DepreciationPercent          DECIMAL(5,2)   NULL,
    AccumulatedDepreciation      DECIMAL(18,2)  NULL,
    ScrapValue                   DECIMAL(18,2)  NULL,
    IncomeTaxDepreciationPercent DECIMAL(5,2)   NULL,
    Remarks                      NVARCHAR(500)  NULL,
    WarrantyVendorId             INT            NULL,
    AmcVendorId                  INT            NULL,
    AmcStart                     DATE           NULL,
    AmcEnd                       DATE           NULL,
    InsuranceStart               DATE           NULL,
    InsuranceEnd                 DATE           NULL;
GO

ALTER TABLE Asset.Asset ADD
    CONSTRAINT FK_Asset_StatusMaster FOREIGN KEY (StatusId) REFERENCES Core.Status (StatusId),
    CONSTRAINT FK_Asset_Brand FOREIGN KEY (BrandId) REFERENCES Core.Brand (BrandId),
    CONSTRAINT FK_Asset_Model FOREIGN KEY (ModelId) REFERENCES Core.Model (ModelId),
    CONSTRAINT FK_Asset_Parent FOREIGN KEY (ParentAssetId) REFERENCES Asset.Asset (AssetId),
    CONSTRAINT FK_Asset_WarrantyVendor FOREIGN KEY (WarrantyVendorId) REFERENCES Core.Vendor (VendorId),
    CONSTRAINT FK_Asset_AmcVendor FOREIGN KEY (AmcVendorId) REFERENCES Core.Vendor (VendorId),
    CONSTRAINT CK_Asset_NotOwnParent CHECK (ParentAssetId IS NULL OR ParentAssetId <> AssetId),
    CONSTRAINT CK_Asset_Latitude CHECK (Latitude IS NULL OR Latitude BETWEEN -90 AND 90),
    CONSTRAINT CK_Asset_Longitude CHECK (Longitude IS NULL OR Longitude BETWEEN -180 AND 180),
    CONSTRAINT CK_Asset_Money CHECK ((CapitalizationPrice IS NULL OR CapitalizationPrice >= 0) AND (AccumulatedDepreciation IS NULL OR AccumulatedDepreciation >= 0)
                                     AND (ScrapValue IS NULL OR ScrapValue >= 0)),
    CONSTRAINT CK_Asset_Percent CHECK ((DepreciationPercent IS NULL OR DepreciationPercent BETWEEN 0 AND 100)
                                       AND (IncomeTaxDepreciationPercent IS NULL OR IncomeTaxDepreciationPercent BETWEEN 0 AND 100)),
    CONSTRAINT CK_Asset_Amc CHECK (AmcEnd IS NULL OR AmcStart IS NULL OR AmcEnd >= AmcStart),
    CONSTRAINT CK_Asset_Insurance CHECK (InsuranceEnd IS NULL OR InsuranceStart IS NULL OR InsuranceEnd >= InsuranceStart);
GO

CREATE INDEX IX_Asset_Parent ON Asset.Asset (TenantId, ParentAssetId) WHERE ParentAssetId IS NOT NULL;
CREATE INDEX IX_Asset_StatusId ON Asset.Asset (TenantId, StatusId) INCLUDE (Status);
GO

/* The lifecycle state an organisation status stands for: the standard codes map one to one, others by their status type. */
CREATE FUNCTION Asset.fn_LifecycleOfStatus (@StatusId INT)
RETURNS VARCHAR(20)
AS
BEGIN
    DECLARE @Code NVARCHAR(50), @Type TINYINT;
    SELECT @Code = Code, @Type = StatusTypeId FROM Core.Status WHERE StatusId = @StatusId;
    RETURN CASE UPPER(@Code)
        WHEN N'INSTORE' THEN 'InStore' WHEN N'ALLOCATED' THEN 'Allocated' WHEN N'INREPAIR' THEN 'InRepair'
        WHEN N'RETIRED' THEN 'Retired' WHEN N'LOST' THEN 'Lost' WHEN N'DISPOSED' THEN 'Disposed'
        ELSE CASE @Type WHEN 1 THEN 'Allocated' WHEN 2 THEN 'InStore' WHEN 3 THEN 'Retired' END END;
END;
GO

/* The organisation status to show for a lifecycle state: the one with the standard code, else the first active one of the matching type. */
CREATE FUNCTION Asset.fn_StatusOfLifecycle (@TenantId INT, @Lifecycle VARCHAR(20))
RETURNS INT
AS
BEGIN
    DECLARE @Id INT = (SELECT TOP (1) StatusId FROM Core.Status WHERE TenantId = @TenantId AND Code = UPPER(@Lifecycle));
    IF @Id IS NULL
        SET @Id = (SELECT TOP (1) StatusId FROM Core.Status
                   WHERE TenantId = @TenantId
                     AND StatusTypeId = CASE WHEN @Lifecycle = 'Allocated' THEN 1 WHEN @Lifecycle IN ('InStore', 'InRepair') THEN 2 ELSE 3 END
                   ORDER BY IsActive DESC, SortOrder, StatusId);
    RETURN @Id;
END;
GO

/* Backfill, one organisation at a time (row-level security shows one tenant per session). */
DECLARE @T INT;
DECLARE tenants CURSOR LOCAL FAST_FORWARD FOR SELECT TenantId FROM Core.Tenant;
OPEN tenants;
FETCH NEXT FROM tenants INTO @T;
WHILE @@FETCH_STATUS = 0
BEGIN
    EXEC sys.sp_set_session_context @key = N'TenantId', @value = @T;
    IF EXISTS (SELECT 1 FROM Asset.Asset WHERE TenantId = @T)
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM Core.Status WHERE TenantId = @T)
            INSERT INTO Core.Status (TenantId, Code, Name, StatusTypeId, SortOrder)
            VALUES (@T, N'INSTORE', N'In store', 2, 10), (@T, N'ALLOCATED', N'Allocated', 1, 20), (@T, N'INREPAIR', N'In repair', 2, 30),
                   (@T, N'RETIRED', N'Retired', 3, 40), (@T, N'LOST', N'Lost', 3, 50), (@T, N'DISPOSED', N'Disposed', 3, 60);

        UPDATE Asset.Asset SET StatusId = Asset.fn_StatusOfLifecycle(@T, Status) WHERE TenantId = @T AND StatusId IS NULL;

        UPDATE a SET BrandId = b.BrandId
        FROM Asset.Asset a
        CROSS APPLY (SELECT TOP (1) BrandId FROM Core.Brand WHERE TenantId = @T AND Name = a.Manufacturer ORDER BY IsActive DESC, BrandId) b
        WHERE a.TenantId = @T AND a.BrandId IS NULL AND a.Manufacturer IS NOT NULL;

        UPDATE a SET ModelId = m.ModelId
        FROM Asset.Asset a
        CROSS APPLY (SELECT TOP (1) ModelId FROM Core.Model WHERE TenantId = @T AND Name = a.Model ORDER BY IsActive DESC, ModelId) m
        WHERE a.TenantId = @T AND a.ModelId IS NULL AND a.Model IS NOT NULL;
    END;
    FETCH NEXT FROM tenants INTO @T;
END;
CLOSE tenants;
DEALLOCATE tenants;
EXEC sys.sp_set_session_context @key = N'TenantId', @value = NULL;
GO
