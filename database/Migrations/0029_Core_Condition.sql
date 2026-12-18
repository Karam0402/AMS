/*
  Condition master (Core.Condition): the physical condition of an asset, such as New, Good or Damaged.
  Replaces the fixed list (New, Good, Fair, Poor, Damaged) that was checked in Asset.Asset and AssetAudit.AuditItem.
  - Asset.Asset.Condition and AssetAudit.AuditItem.Condition now hold a condition code of the tenant's master.
    The existing values are turned into the standard codes (NEW, GOOD, FAIR, POOR, DAMAGED).
  - IsDamaged marks the conditions an audit reports as damaged (Poor and Damaged in the standard set).
  - Every organisation gets the standard set here; new ones get it from Core.usp_Condition_EnsureDefaults.
*/
CREATE TABLE Core.Condition
(
    ConditionId  INT IDENTITY(1,1) NOT NULL,
    TenantId     INT            NOT NULL,
    Code         VARCHAR(20)    NOT NULL,
    Name         NVARCHAR(100)  NOT NULL,
    Description  NVARCHAR(500)  NULL,
    IsDamaged    BIT            NOT NULL CONSTRAINT DF_Condition_IsDamaged DEFAULT 0,
    SortOrder    INT            NOT NULL CONSTRAINT DF_Condition_SortOrder DEFAULT 0,
    IsActive     BIT            NOT NULL CONSTRAINT DF_Condition_IsActive DEFAULT 1,
    CreatedBy    BIGINT         NULL,
    CreatedAt    DATETIME2(3)   NOT NULL CONSTRAINT DF_Condition_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy   BIGINT         NULL,
    ModifiedAt   DATETIME2(3)   NULL,
    RowVer       ROWVERSION     NOT NULL,
    CONSTRAINT PK_Condition PRIMARY KEY CLUSTERED (ConditionId),
    CONSTRAINT UQ_Condition_Tenant_Code UNIQUE (TenantId, Code),
    CONSTRAINT FK_Condition_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId)
);
GO
ALTER SECURITY POLICY Security.TenantIsolationPolicy
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.Condition,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.Condition;
GO

/* The fixed list is replaced by the master. */
ALTER TABLE Asset.Asset DROP CONSTRAINT CK_Asset_Condition;
ALTER TABLE AssetAudit.AuditItem DROP CONSTRAINT CK_AuditItem_Condition;
ALTER TABLE Asset.Asset DROP CONSTRAINT DF_Asset_Condition;
ALTER TABLE Asset.Asset ADD CONSTRAINT DF_Asset_Condition DEFAULT 'GOOD' FOR Condition;
GO

/* Seed and convert, one organisation at a time (row-level security shows one tenant per session). */
DECLARE @T INT;
DECLARE tenants CURSOR LOCAL FAST_FORWARD FOR SELECT TenantId FROM Core.Tenant;
OPEN tenants;
FETCH NEXT FROM tenants INTO @T;
WHILE @@FETCH_STATUS = 0
BEGIN
    EXEC sys.sp_set_session_context @key = N'TenantId', @value = @T;
    IF NOT EXISTS (SELECT 1 FROM Core.Condition WHERE TenantId = @T)
        INSERT INTO Core.Condition (TenantId, Code, Name, IsDamaged, SortOrder)
        VALUES (@T, 'NEW', N'New', 0, 10), (@T, 'GOOD', N'Good', 0, 20), (@T, 'FAIR', N'Fair', 0, 30),
               (@T, 'POOR', N'Poor', 1, 40), (@T, 'DAMAGED', N'Damaged', 1, 50);
    UPDATE Asset.Asset SET Condition = UPPER(Condition) WHERE TenantId = @T AND Condition <> UPPER(Condition) COLLATE Latin1_General_CS_AS;
    UPDATE AssetAudit.AuditItem SET Condition = UPPER(Condition)
    WHERE TenantId = @T AND Condition IS NOT NULL AND Condition <> UPPER(Condition) COLLATE Latin1_General_CS_AS;
    FETCH NEXT FROM tenants INTO @T;
END;
CLOSE tenants;
DEALLOCATE tenants;
EXEC sys.sp_set_session_context @key = N'TenantId', @value = NULL;
GO
