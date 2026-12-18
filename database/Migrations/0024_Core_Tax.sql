/*
  Tax settings, kept in Core like the other masters: tax groups (for example GST, VAT) and tax rates, each rate
  belonging to one group (for example "CGST 9%" in GST).
*/
CREATE TABLE Core.TaxGroup
(
    TaxGroupId   INT IDENTITY(1,1) NOT NULL,
    TenantId     INT            NOT NULL,
    Code         NVARCHAR(50)   NOT NULL,
    Name         NVARCHAR(200)  NOT NULL,
    IsActive     BIT            NOT NULL CONSTRAINT DF_TaxGroup_IsActive DEFAULT 1,
    CreatedBy    BIGINT         NULL,
    CreatedAt    DATETIME2(3)   NOT NULL CONSTRAINT DF_TaxGroup_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy   BIGINT         NULL,
    ModifiedAt   DATETIME2(3)   NULL,
    RowVer       ROWVERSION     NOT NULL,
    CONSTRAINT PK_TaxGroup PRIMARY KEY CLUSTERED (TaxGroupId),
    CONSTRAINT UQ_TaxGroup_Tenant_Code UNIQUE (TenantId, Code),
    CONSTRAINT FK_TaxGroup_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId)
);
GO
CREATE INDEX IX_TaxGroup_Tenant_Name ON Core.TaxGroup (TenantId, Name);
GO
CREATE TABLE Core.TaxRate
(
    TaxRateId    INT IDENTITY(1,1) NOT NULL,
    TenantId     INT            NOT NULL,
    Code         NVARCHAR(50)   NOT NULL,
    Name         NVARCHAR(200)  NOT NULL,
    RatePercent  DECIMAL(7,3)   NOT NULL,
    TaxGroupId   INT            NOT NULL,
    IsActive     BIT            NOT NULL CONSTRAINT DF_TaxRate_IsActive DEFAULT 1,
    CreatedBy    BIGINT         NULL,
    CreatedAt    DATETIME2(3)   NOT NULL CONSTRAINT DF_TaxRate_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy   BIGINT         NULL,
    ModifiedAt   DATETIME2(3)   NULL,
    RowVer       ROWVERSION     NOT NULL,
    CONSTRAINT PK_TaxRate PRIMARY KEY CLUSTERED (TaxRateId),
    CONSTRAINT UQ_TaxRate_Tenant_Code UNIQUE (TenantId, Code),
    CONSTRAINT CK_TaxRate_Percent CHECK (RatePercent >= 0 AND RatePercent <= 100),
    CONSTRAINT FK_TaxRate_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_TaxRate_Group FOREIGN KEY (TaxGroupId) REFERENCES Core.TaxGroup (TaxGroupId)
);
GO
CREATE INDEX IX_TaxRate_Tenant_Name ON Core.TaxRate (TenantId, Name);
CREATE INDEX IX_TaxRate_Group ON Core.TaxRate (TaxGroupId);
GO
ALTER SECURITY POLICY Security.TenantIsolationPolicy
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.TaxGroup,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.TaxGroup,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.TaxRate,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.TaxRate;
GO
