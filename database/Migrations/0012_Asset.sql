/*
  Phase 4: Asset management.
  - Masters: categories (a tree, up to 5 levels), asset types (each may link a Form Builder form for custom fields),
    vendors.
  - Asset register: one row per asset with purchase, warranty, placement (location, department, assigned user) and
    status. Custom fields are stored as JSON with the form version they were entered against.
  - Asset.AssetMovement: every registration, allocation, return, transfer, status change and disposal, in order.
    It is the asset's history; business audit keeps the field-level changes.
  - Core.Document: files attached to any record (assets now; tickets and audits later). Files live on disk outside
    the web root; the table keeps metadata and a SHA-256 hash.
  - Asset.vw_AssetRef: the published, read-only view other modules (maintenance, tickets, audit) may use.
*/
CREATE TABLE Asset.Category
(
    CategoryId        INT IDENTITY(1,1) NOT NULL,
    TenantId          INT            NOT NULL,
    Code              NVARCHAR(50)   NOT NULL,
    Name              NVARCHAR(200)  NOT NULL,
    ParentCategoryId  INT            NULL,
    Depth             TINYINT        NOT NULL CONSTRAINT DF_Category_Depth DEFAULT 1,
    UsefulLifeMonths  INT            NULL,
    Description       NVARCHAR(500)  NULL,
    IsActive          BIT            NOT NULL CONSTRAINT DF_Category_IsActive DEFAULT 1,
    CreatedBy         BIGINT         NULL,
    CreatedAt         DATETIME2(3)   NOT NULL CONSTRAINT DF_Category_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy        BIGINT         NULL,
    ModifiedAt        DATETIME2(3)   NULL,
    RowVer            ROWVERSION     NOT NULL,
    CONSTRAINT PK_Category PRIMARY KEY CLUSTERED (CategoryId),
    CONSTRAINT UQ_Category_Tenant_Code UNIQUE (TenantId, Code),
    CONSTRAINT FK_Category_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_Category_Parent FOREIGN KEY (ParentCategoryId) REFERENCES Asset.Category (CategoryId),
    CONSTRAINT CK_Category_Depth CHECK (Depth BETWEEN 1 AND 5),
    CONSTRAINT CK_Category_Life CHECK (UsefulLifeMonths IS NULL OR UsefulLifeMonths BETWEEN 1 AND 1200)
);
GO
CREATE INDEX IX_Category_Tenant_Parent ON Asset.Category (TenantId, ParentCategoryId, Name);
GO

CREATE TABLE Asset.AssetType
(
    AssetTypeId  INT IDENTITY(1,1) NOT NULL,
    TenantId     INT            NOT NULL,
    Code         NVARCHAR(50)   NOT NULL,
    Name         NVARCHAR(200)  NOT NULL,
    CategoryId   INT            NOT NULL,
    FormCode     NVARCHAR(30)   NULL,  -- Form Builder form whose fields are this type's custom fields
    Description  NVARCHAR(500)  NULL,
    IsActive     BIT            NOT NULL CONSTRAINT DF_AssetType_IsActive DEFAULT 1,
    CreatedBy    BIGINT         NULL,
    CreatedAt    DATETIME2(3)   NOT NULL CONSTRAINT DF_AssetType_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy   BIGINT         NULL,
    ModifiedAt   DATETIME2(3)   NULL,
    RowVer       ROWVERSION     NOT NULL,
    CONSTRAINT PK_AssetType PRIMARY KEY CLUSTERED (AssetTypeId),
    CONSTRAINT UQ_AssetType_Tenant_Code UNIQUE (TenantId, Code),
    CONSTRAINT FK_AssetType_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_AssetType_Category FOREIGN KEY (CategoryId) REFERENCES Asset.Category (CategoryId)
);
GO

CREATE TABLE Asset.Vendor
(
    VendorId     INT IDENTITY(1,1) NOT NULL,
    TenantId     INT            NOT NULL,
    Code         NVARCHAR(50)   NOT NULL,
    Name         NVARCHAR(200)  NOT NULL,
    ContactName  NVARCHAR(200)  NULL,
    Email        NVARCHAR(256)  NULL,
    Phone        NVARCHAR(50)   NULL,
    TaxNumber    NVARCHAR(50)   NULL,
    Address      NVARCHAR(500)  NULL,
    IsActive     BIT            NOT NULL CONSTRAINT DF_Vendor_IsActive DEFAULT 1,
    CreatedBy    BIGINT         NULL,
    CreatedAt    DATETIME2(3)   NOT NULL CONSTRAINT DF_Vendor_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy   BIGINT         NULL,
    ModifiedAt   DATETIME2(3)   NULL,
    RowVer       ROWVERSION     NOT NULL,
    CONSTRAINT PK_Vendor PRIMARY KEY CLUSTERED (VendorId),
    CONSTRAINT UQ_Vendor_Tenant_Code UNIQUE (TenantId, Code),
    CONSTRAINT FK_Vendor_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId)
);
GO
CREATE INDEX IX_Vendor_Tenant_Name ON Asset.Vendor (TenantId, Name);
GO

CREATE TABLE Asset.Asset
(
    AssetId           BIGINT IDENTITY(1,1) NOT NULL,
    TenantId          INT              NOT NULL,
    AssetTag          NVARCHAR(60)     NOT NULL,  -- generated identification number, printed as barcode / QR
    Name              NVARCHAR(200)    NOT NULL,
    CategoryId        INT              NOT NULL,
    AssetTypeId       INT              NOT NULL,
    Classification    NVARCHAR(30)     NOT NULL CONSTRAINT DF_Asset_Class DEFAULT N'Fixed',
    SerialNumber      NVARCHAR(100)    NULL,
    Manufacturer      NVARCHAR(100)    NULL,
    Model             NVARCHAR(100)    NULL,
    Description       NVARCHAR(1000)   NULL,
    Status            VARCHAR(20)      NOT NULL CONSTRAINT DF_Asset_Status DEFAULT 'InStore',
    Condition         VARCHAR(20)      NOT NULL CONSTRAINT DF_Asset_Condition DEFAULT 'Good',
    LocationId        INT              NULL,
    DepartmentId      INT              NULL,
    AssignedUserId    BIGINT           NULL,
    AssignedAt        DATETIME2(3)     NULL,
    VendorId          INT              NULL,
    PurchaseDate      DATE             NULL,
    PurchaseCost      DECIMAL(18,2)    NULL,
    CurrencyCode      CHAR(3)          NULL,
    InvoiceNumber     NVARCHAR(50)     NULL,
    PurchaseOrderNo   NVARCHAR(50)     NULL,
    WarrantyStart     DATE             NULL,
    WarrantyExpiry    DATE             NULL,
    WarrantyNotes     NVARCHAR(500)    NULL,
    ExtraJson         NVARCHAR(MAX)    NULL,
    FormCode          NVARCHAR(30)     NULL,
    FormVersionNo     INT              NULL,
    DisposedAt        DATE             NULL,
    DisposalMethod    VARCHAR(20)      NULL,
    DisposalValue     DECIMAL(18,2)    NULL,
    IsDeleted         BIT              NOT NULL CONSTRAINT DF_Asset_IsDeleted DEFAULT 0,
    CreatedBy         BIGINT           NULL,
    CreatedAt         DATETIME2(3)     NOT NULL CONSTRAINT DF_Asset_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy        BIGINT           NULL,
    ModifiedAt        DATETIME2(3)     NULL,
    RowVer            ROWVERSION       NOT NULL,
    CONSTRAINT PK_Asset PRIMARY KEY CLUSTERED (AssetId),
    CONSTRAINT UQ_Asset_Tenant_Tag UNIQUE (TenantId, AssetTag),
    CONSTRAINT FK_Asset_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_Asset_Category FOREIGN KEY (CategoryId) REFERENCES Asset.Category (CategoryId),
    CONSTRAINT FK_Asset_Type FOREIGN KEY (AssetTypeId) REFERENCES Asset.AssetType (AssetTypeId),
    CONSTRAINT FK_Asset_Location FOREIGN KEY (LocationId) REFERENCES Core.Location (LocationId),
    CONSTRAINT FK_Asset_Department FOREIGN KEY (DepartmentId) REFERENCES Core.Department (DepartmentId),
    CONSTRAINT FK_Asset_User FOREIGN KEY (AssignedUserId) REFERENCES Security.UserAccount (UserId),
    CONSTRAINT FK_Asset_Vendor FOREIGN KEY (VendorId) REFERENCES Asset.Vendor (VendorId),
    CONSTRAINT CK_Asset_Status CHECK (Status IN ('InStore', 'Allocated', 'InRepair', 'Retired', 'Lost', 'Disposed')),
    CONSTRAINT CK_Asset_Condition CHECK (Condition IN ('New', 'Good', 'Fair', 'Poor', 'Damaged')),
    CONSTRAINT CK_Asset_Class CHECK (Classification IN (N'Fixed', N'IT', N'Furniture', N'Vehicle', N'Machinery', N'Consumable', N'Other')),
    CONSTRAINT CK_Asset_Cost CHECK (PurchaseCost IS NULL OR PurchaseCost >= 0),
    CONSTRAINT CK_Asset_Warranty CHECK (WarrantyExpiry IS NULL OR WarrantyStart IS NULL OR WarrantyExpiry >= WarrantyStart),
    CONSTRAINT CK_Asset_Extra CHECK (ExtraJson IS NULL OR ISJSON(ExtraJson) = 1),
    CONSTRAINT CK_Asset_Disposal CHECK (DisposalMethod IS NULL OR DisposalMethod IN ('Sold', 'Scrapped', 'Donated', 'WrittenOff', 'Returned'))
);
GO
CREATE INDEX IX_Asset_Tenant_Status ON Asset.Asset (TenantId, Status) INCLUDE (CategoryId, LocationId, DepartmentId) WHERE IsDeleted = 0;
CREATE INDEX IX_Asset_Tenant_Category ON Asset.Asset (TenantId, CategoryId) WHERE IsDeleted = 0;
CREATE INDEX IX_Asset_Tenant_Location ON Asset.Asset (TenantId, LocationId) WHERE IsDeleted = 0;
CREATE INDEX IX_Asset_Tenant_Department ON Asset.Asset (TenantId, DepartmentId) WHERE IsDeleted = 0;
CREATE INDEX IX_Asset_Tenant_User ON Asset.Asset (TenantId, AssignedUserId) WHERE IsDeleted = 0 AND AssignedUserId IS NOT NULL;
CREATE INDEX IX_Asset_Tenant_Warranty ON Asset.Asset (TenantId, WarrantyExpiry) WHERE IsDeleted = 0 AND WarrantyExpiry IS NOT NULL;
CREATE INDEX IX_Asset_Tenant_Name ON Asset.Asset (TenantId, Name) WHERE IsDeleted = 0;
CREATE INDEX IX_Asset_Tenant_Serial ON Asset.Asset (TenantId, SerialNumber) WHERE IsDeleted = 0 AND SerialNumber IS NOT NULL;
GO

CREATE TABLE Asset.AssetMovement
(
    MovementId        BIGINT IDENTITY(1,1) NOT NULL,
    TenantId          INT            NOT NULL,
    AssetId           BIGINT         NOT NULL,
    MovementType      VARCHAR(20)    NOT NULL,
    EffectiveDate     DATE           NOT NULL,
    FromStatus        VARCHAR(20)    NULL,
    ToStatus          VARCHAR(20)    NOT NULL,
    FromLocationId    INT            NULL,
    ToLocationId      INT            NULL,
    FromDepartmentId  INT            NULL,
    ToDepartmentId    INT            NULL,
    FromUserId        BIGINT         NULL,
    ToUserId          BIGINT         NULL,
    Remarks           NVARCHAR(500)  NULL,
    CreatedBy         BIGINT         NULL,
    CreatedAt         DATETIME2(3)   NOT NULL CONSTRAINT DF_AssetMovement_CreatedAt DEFAULT SYSUTCDATETIME(),
    CorrelationId     VARCHAR(64)    NULL,
    CONSTRAINT PK_AssetMovement PRIMARY KEY CLUSTERED (MovementId),
    CONSTRAINT FK_AssetMovement_Asset FOREIGN KEY (AssetId) REFERENCES Asset.Asset (AssetId),
    CONSTRAINT CK_AssetMovement_Type CHECK (MovementType IN ('Register', 'Allocate', 'Return', 'Transfer', 'StatusChange', 'Dispose', 'Update'))
);
GO
CREATE INDEX IX_AssetMovement_Asset ON Asset.AssetMovement (TenantId, AssetId, MovementId);
GO

CREATE TABLE Core.Document
(
    DocumentId    BIGINT IDENTITY(1,1) NOT NULL,
    PublicId      UNIQUEIDENTIFIER NOT NULL CONSTRAINT DF_Document_PublicId DEFAULT NEWSEQUENTIALID(),
    TenantId      INT              NOT NULL,
    OwnerModule   NVARCHAR(30)     NOT NULL,  -- Asset, Ticket, AssetAudit, Maintenance
    OwnerType     NVARCHAR(50)     NOT NULL,  -- Asset, Ticket, WorkOrder, AuditItem ...
    OwnerId       NVARCHAR(64)     NOT NULL,  -- the owner's public key (asset tag, ticket number ...)
    FileName      NVARCHAR(255)    NOT NULL,
    ContentType   NVARCHAR(100)    NOT NULL,
    SizeBytes     BIGINT           NOT NULL,
    Sha256        CHAR(64)         NOT NULL,
    StorageKey    NVARCHAR(200)    NOT NULL,  -- relative path under the configured storage root; never shown to users
    Category      NVARCHAR(30)     NOT NULL CONSTRAINT DF_Document_Category DEFAULT N'Document',
    UploadedBy    BIGINT           NULL,
    UploadedAt    DATETIME2(3)     NOT NULL CONSTRAINT DF_Document_UploadedAt DEFAULT SYSUTCDATETIME(),
    IsDeleted     BIT              NOT NULL CONSTRAINT DF_Document_IsDeleted DEFAULT 0,
    DeletedBy     BIGINT           NULL,
    DeletedAt     DATETIME2(3)     NULL,
    CONSTRAINT PK_Document PRIMARY KEY CLUSTERED (DocumentId),
    CONSTRAINT UQ_Document_PublicId UNIQUE (PublicId),
    CONSTRAINT FK_Document_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT CK_Document_Size CHECK (SizeBytes BETWEEN 1 AND 52428800),
    CONSTRAINT CK_Document_Category CHECK (Category IN (N'Document', N'Image', N'Invoice', N'Warranty', N'Evidence', N'Other'))
);
GO
CREATE INDEX IX_Document_Owner ON Core.Document (TenantId, OwnerModule, OwnerType, OwnerId) WHERE IsDeleted = 0;
GO

ALTER SECURITY POLICY Security.TenantIsolationPolicy
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Asset.Category,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Asset.Category,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Asset.AssetType,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Asset.AssetType,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Asset.Vendor,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Asset.Vendor,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Asset.Asset,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Asset.Asset,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Asset.AssetMovement,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Asset.AssetMovement,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.Document,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.Document;
GO

/* The read-only shape of an asset that other modules may use. Columns here are a contract: add, never remove. */
CREATE VIEW Asset.vw_AssetRef
AS
SELECT a.TenantId, a.AssetId, a.AssetTag, a.Name, a.Status, a.Condition, a.SerialNumber, a.CategoryId, c.Code AS CategoryCode,
       c.Name AS CategoryName, a.LocationId, a.DepartmentId, a.AssignedUserId, a.PurchaseCost, a.WarrantyExpiry
FROM Asset.Asset a
INNER JOIN Asset.Category c ON c.CategoryId = a.CategoryId
WHERE a.IsDeleted = 0;
GO

MERGE Security.Permission AS target
USING (VALUES
    (N'Asset.Assets.Read',     N'Asset', N'View assets, their history and documents'),
    (N'Asset.Assets.Manage',   N'Asset', N'Register assets and edit their details and documents'),
    (N'Asset.Assets.Move',     N'Asset', N'Allocate, return and transfer assets and change their status'),
    (N'Asset.Assets.Dispose',  N'Asset', N'Dispose of assets'),
    (N'Asset.Masters.Manage',  N'Asset', N'Manage asset categories, types and vendors')
) AS source (Code, Module, Description)
ON target.Code = source.Code
WHEN MATCHED THEN UPDATE SET Module = source.Module, Description = source.Description, IsActive = 1
WHEN NOT MATCHED THEN INSERT (Code, Module, Description) VALUES (source.Code, source.Module, source.Description);
GO
