/*
  Two more organisation-level masters, flat (no parent/child), shared by every module:
  - Core.Branch: a branch office, optionally of one company (Core.Organization) and at one location.
  - Core.Model: an asset model (make and model number), optionally of one category.
*/
CREATE TABLE Core.Branch
(
    BranchId        INT IDENTITY(1,1) NOT NULL,
    TenantId        INT            NOT NULL,
    Code            NVARCHAR(50)   NOT NULL,
    Name            NVARCHAR(200)  NOT NULL,
    OrganizationId  INT            NULL,
    LocationId      INT            NULL,
    ContactName     NVARCHAR(200)  NULL,
    Email           NVARCHAR(256)  NULL,
    Phone           NVARCHAR(50)   NULL,
    AddressLine1    NVARCHAR(200)  NULL,
    AddressLine2    NVARCHAR(200)  NULL,
    City            NVARCHAR(100)  NULL,
    State           NVARCHAR(100)  NULL,
    PostalCode      NVARCHAR(20)   NULL,
    Country         NVARCHAR(100)  NULL,
    IsActive        BIT            NOT NULL CONSTRAINT DF_Branch_IsActive DEFAULT 1,
    CreatedBy       BIGINT         NULL,
    CreatedAt       DATETIME2(3)   NOT NULL CONSTRAINT DF_Branch_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy      BIGINT         NULL,
    ModifiedAt      DATETIME2(3)   NULL,
    RowVer          ROWVERSION     NOT NULL,
    CONSTRAINT PK_Branch PRIMARY KEY CLUSTERED (BranchId),
    CONSTRAINT UQ_Branch_Tenant_Code UNIQUE (TenantId, Code),
    CONSTRAINT FK_Branch_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_Branch_Organization FOREIGN KEY (OrganizationId) REFERENCES Core.Organization (OrganizationId),
    CONSTRAINT FK_Branch_Location FOREIGN KEY (LocationId) REFERENCES Core.Location (LocationId)
);
GO
CREATE INDEX IX_Branch_Tenant_Name ON Core.Branch (TenantId, Name);
GO
CREATE TABLE Core.Model
(
    ModelId         INT IDENTITY(1,1) NOT NULL,
    TenantId        INT            NOT NULL,
    Code            NVARCHAR(50)   NOT NULL,
    Name            NVARCHAR(200)  NOT NULL,
    CategoryId      INT            NULL,
    Manufacturer    NVARCHAR(200)  NULL,
    ModelNumber     NVARCHAR(100)  NULL,
    Description     NVARCHAR(1000) NULL,
    IsActive        BIT            NOT NULL CONSTRAINT DF_Model_IsActive DEFAULT 1,
    CreatedBy       BIGINT         NULL,
    CreatedAt       DATETIME2(3)   NOT NULL CONSTRAINT DF_Model_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy      BIGINT         NULL,
    ModifiedAt      DATETIME2(3)   NULL,
    RowVer          ROWVERSION     NOT NULL,
    CONSTRAINT PK_Model PRIMARY KEY CLUSTERED (ModelId),
    CONSTRAINT UQ_Model_Tenant_Code UNIQUE (TenantId, Code),
    CONSTRAINT FK_Model_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_Model_Category FOREIGN KEY (CategoryId) REFERENCES Core.Category (CategoryId)
);
GO
CREATE INDEX IX_Model_Tenant_Name ON Core.Model (TenantId, Name);
GO
ALTER SECURITY POLICY Security.TenantIsolationPolicy
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.Branch,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.Branch,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.Model,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.Model;
GO
