/*
  Brand, not Branch: Core.Branch (added in 0021, still empty) is replaced by Core.Brand, and each asset model can
  belong to one brand (Core.Model.BrandId replaces the free-text Manufacturer). Stops if any branch was entered.
*/
IF EXISTS (SELECT 1 FROM Core.Branch)
    THROW 50999, 'BRANCH_HAS_DATA|Core.Branch has rows; move them before replacing it with Core.Brand.', 1;
GO
DROP PROCEDURE IF EXISTS Core.usp_Branch_List;
DROP PROCEDURE IF EXISTS Core.usp_Branch_Save;
GO
ALTER SECURITY POLICY Security.TenantIsolationPolicy
    DROP FILTER PREDICATE ON Core.Branch,
    DROP BLOCK PREDICATE ON Core.Branch;
GO
DROP TABLE Core.Branch;
GO
CREATE TABLE Core.Brand
(
    BrandId      INT IDENTITY(1,1) NOT NULL,
    TenantId     INT            NOT NULL,
    Code         NVARCHAR(50)   NOT NULL,
    Name         NVARCHAR(200)  NOT NULL,
    Description  NVARCHAR(500)  NULL,
    Website      NVARCHAR(256)  NULL,
    IsActive     BIT            NOT NULL CONSTRAINT DF_Brand_IsActive DEFAULT 1,
    CreatedBy    BIGINT         NULL,
    CreatedAt    DATETIME2(3)   NOT NULL CONSTRAINT DF_Brand_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy   BIGINT         NULL,
    ModifiedAt   DATETIME2(3)   NULL,
    RowVer       ROWVERSION     NOT NULL,
    CONSTRAINT PK_Brand PRIMARY KEY CLUSTERED (BrandId),
    CONSTRAINT UQ_Brand_Tenant_Code UNIQUE (TenantId, Code),
    CONSTRAINT FK_Brand_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId)
);
GO
CREATE INDEX IX_Brand_Tenant_Name ON Core.Brand (TenantId, Name);
GO
ALTER SECURITY POLICY Security.TenantIsolationPolicy
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.Brand,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.Brand;
GO
ALTER TABLE Core.Model ADD BrandId INT NULL CONSTRAINT FK_Model_Brand REFERENCES Core.Brand (BrandId);
GO
ALTER TABLE Core.Model DROP COLUMN Manufacturer;
GO
CREATE INDEX IX_Model_Brand ON Core.Model (BrandId) WHERE BrandId IS NOT NULL;
GO
