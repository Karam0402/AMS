/*
  Barcode / label templates (Administration › Template › Barcode Templates). A template prints labels for the
  records of one data source (Asset, Location, Department, Ticket, Vendor, or a published Form Builder form).
  The size is kept in its unit (mm or inch); the design (elements and their positions, in mm) and the page layout
  (label printer roll or A4 sheet) are JSON, written and read only by the designer.
*/
CREATE TABLE Core.LabelTemplate
(
    LabelTemplateId INT IDENTITY(1,1) NOT NULL,
    TenantId        INT            NOT NULL,
    Code            NVARCHAR(50)   NOT NULL,
    Name            NVARCHAR(200)  NOT NULL,
    SourceType      VARCHAR(20)    NOT NULL,
    FormCode        NVARCHAR(30)   NULL,
    Unit            VARCHAR(4)     NOT NULL CONSTRAINT DF_LabelTemplate_Unit DEFAULT 'mm',
    Width           DECIMAL(8,2)   NOT NULL,
    Height          DECIMAL(8,2)   NOT NULL,
    LayoutJson      NVARCHAR(2000) NULL,
    DesignJson      NVARCHAR(MAX)  NULL,
    IsDefault       BIT            NOT NULL CONSTRAINT DF_LabelTemplate_IsDefault DEFAULT 0,
    IsActive        BIT            NOT NULL CONSTRAINT DF_LabelTemplate_IsActive DEFAULT 1,
    CreatedBy       BIGINT         NULL,
    CreatedAt       DATETIME2(3)   NOT NULL CONSTRAINT DF_LabelTemplate_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy      BIGINT         NULL,
    ModifiedAt      DATETIME2(3)   NULL,
    RowVer          ROWVERSION     NOT NULL,
    CONSTRAINT PK_LabelTemplate PRIMARY KEY CLUSTERED (LabelTemplateId),
    CONSTRAINT UQ_LabelTemplate_Tenant_Code UNIQUE (TenantId, Code),
    CONSTRAINT CK_LabelTemplate_Source CHECK (SourceType IN ('Asset', 'Location', 'Department', 'Ticket', 'Vendor', 'Form')),
    CONSTRAINT CK_LabelTemplate_Form CHECK ((SourceType = 'Form' AND FormCode IS NOT NULL) OR (SourceType <> 'Form' AND FormCode IS NULL)),
    CONSTRAINT CK_LabelTemplate_Unit CHECK (Unit IN ('mm', 'in')),
    CONSTRAINT CK_LabelTemplate_Size CHECK (Width > 0 AND Height > 0 AND Width <= 1000 AND Height <= 1000),
    CONSTRAINT CK_LabelTemplate_Design CHECK (DesignJson IS NULL OR ISJSON(DesignJson) = 1),
    CONSTRAINT CK_LabelTemplate_Layout CHECK (LayoutJson IS NULL OR ISJSON(LayoutJson) = 1),
    CONSTRAINT FK_LabelTemplate_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId)
);
GO
CREATE INDEX IX_LabelTemplate_Tenant_Source ON Core.LabelTemplate (TenantId, SourceType, FormCode) INCLUDE (Name, IsDefault, IsActive);
GO
ALTER SECURITY POLICY Security.TenantIsolationPolicy
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.LabelTemplate,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.LabelTemplate;
GO
