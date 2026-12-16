/*
  Phase 3 step 2: organisation masters and tenant management.
  - Extra fields (JSON, from a linked Form Builder form) on organisations, departments and locations
  - Tree depth on departments and locations (1 = top level, at most 10), kept by the save procedures
  - Indexes for loading one tree level at a time and for prefix search by code or name
  - Core.MasterForm: which form supplies a master's extra fields
*/
ALTER TABLE Core.Organization ADD
    ExtraJson  NVARCHAR(MAX) NULL CONSTRAINT CK_Organization_ExtraJson CHECK (ExtraJson IS NULL OR ISJSON(ExtraJson) = 1);
GO

ALTER TABLE Core.Department ADD
    Depth      TINYINT       NOT NULL CONSTRAINT DF_Department_Depth DEFAULT 1,
    ExtraJson  NVARCHAR(MAX) NULL CONSTRAINT CK_Department_ExtraJson CHECK (ExtraJson IS NULL OR ISJSON(ExtraJson) = 1),
    CONSTRAINT CK_Department_Depth CHECK (Depth BETWEEN 1 AND 10);
GO

ALTER TABLE Core.Location ADD
    Depth      TINYINT       NOT NULL CONSTRAINT DF_Location_Depth DEFAULT 1,
    ExtraJson  NVARCHAR(MAX) NULL CONSTRAINT CK_Location_ExtraJson CHECK (ExtraJson IS NULL OR ISJSON(ExtraJson) = 1),
    CONSTRAINT CK_Location_Depth CHECK (Depth BETWEEN 1 AND 10);
GO

CREATE INDEX IX_Department_Tenant_Parent ON Core.Department (TenantId, ParentDepartmentId, Name) INCLUDE (Code, IsActive, IsDeleted);
CREATE INDEX IX_Department_Tenant_Name ON Core.Department (TenantId, Name) INCLUDE (Code, IsActive, IsDeleted);
DROP INDEX IX_Location_Tenant_Parent ON Core.Location;
CREATE INDEX IX_Location_Tenant_Parent ON Core.Location (TenantId, ParentLocationId, Name) INCLUDE (Code, LocationType, IsActive, IsDeleted);
CREATE INDEX IX_Location_Tenant_Name ON Core.Location (TenantId, Name) INCLUDE (Code, ParentLocationId, LocationType, IsActive, IsDeleted);
GO

CREATE TABLE Core.MasterForm
(
    TenantId    INT           NOT NULL,
    MasterType  VARCHAR(20)   NOT NULL,
    FormCode    NVARCHAR(30)  NOT NULL,
    ModifiedBy  BIGINT        NULL,
    ModifiedAt  DATETIME2(3)  NOT NULL CONSTRAINT DF_MasterForm_ModifiedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_MasterForm PRIMARY KEY CLUSTERED (TenantId, MasterType),
    CONSTRAINT FK_MasterForm_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT CK_MasterForm_Type CHECK (MasterType IN ('Organization', 'Department', 'Location'))
);
GO

ALTER SECURITY POLICY Security.TenantIsolationPolicy
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.MasterForm,
    ADD BLOCK  PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.MasterForm;
GO

/* The SYSTEM organisation's operator role, if SYSTEM already exists. New installs get it from Admin.usp_Bootstrap_Tenant. */
DECLARE @SystemId INT = (SELECT TenantId FROM Core.Tenant WHERE Code = N'SYSTEM');
IF @SystemId IS NOT NULL
BEGIN
    EXEC sys.sp_set_session_context @key = N'TenantId', @value = @SystemId;
    IF NOT EXISTS (SELECT 1 FROM Security.Role WHERE TenantId = @SystemId AND Code = N'OPERATOR')
    BEGIN
        INSERT INTO Security.Role (TenantId, Code, Name, Description, IsAdministrator, IsSystem)
        VALUES (@SystemId, N'OPERATOR', N'Platform operator', N'Creates, suspends and reactivates customer organisations. Sees counts, never customer records.', 0, 1);
        INSERT INTO Security.RolePermission (TenantId, RoleId, PermissionId)
        SELECT @SystemId, SCOPE_IDENTITY(), p.PermissionId
        FROM Security.Permission AS p
        WHERE p.IsActive = 1 AND p.Code IN (N'System.Tenants.Manage', N'Platform.Logs.Read');
    END;
    EXEC sys.sp_set_session_context @key = N'TenantId', @value = NULL;
END;
GO
