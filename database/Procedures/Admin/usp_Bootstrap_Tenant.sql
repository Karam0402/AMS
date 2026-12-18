/*
  Provisioning only (run by the DbMigrator under an owner login; never granted to AmsAppRole).
  Creates a tenant with an Administrator role and an administrator user, or updates the admin password if they exist.
  Sets SESSION_CONTEXT for this session so Row-Level Security accepts the inserts.
*/
CREATE OR ALTER PROCEDURE Admin.usp_Bootstrap_Tenant
    @TenantCode         NVARCHAR(50),
    @TenantName         NVARCHAR(200),
    @AdminUserName      NVARCHAR(100),
    @AdminDisplayName   NVARCHAR(200),
    @AdminEmail         NVARCHAR(256) = NULL,
    @AdminPasswordHash  NVARCHAR(500)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TenantId INT, @RoleId INT, @UserId BIGINT;

    BEGIN TRANSACTION;

    SELECT @TenantId = TenantId FROM Core.Tenant WHERE Code = @TenantCode;
    IF @TenantId IS NULL
    BEGIN
        INSERT INTO Core.Tenant (Code, Name) VALUES (@TenantCode, @TenantName);
        SET @TenantId = SCOPE_IDENTITY();
    END;

    EXEC sys.sp_set_session_context @key = N'TenantId', @value = @TenantId;

    SELECT @RoleId = RoleId FROM Security.Role WHERE TenantId = @TenantId AND Code = N'ADMIN';
    IF @RoleId IS NULL
    BEGIN
        INSERT INTO Security.Role (TenantId, Code, Name, Description, IsAdministrator, IsSystem)
        VALUES (@TenantId, N'ADMIN', N'Administrator', N'Full access to every module and setting.', 1, 1);
        SET @RoleId = SCOPE_IDENTITY();
    END;

    SELECT @UserId = UserId FROM Security.UserAccount WHERE TenantId = @TenantId AND NormalizedUserName = UPPER(@AdminUserName);
    IF @UserId IS NULL
    BEGIN
        INSERT INTO Security.UserAccount (TenantId, UserName, NormalizedUserName, Email, DisplayName, PasswordHash)
        VALUES (@TenantId, @AdminUserName, UPPER(@AdminUserName), @AdminEmail, @AdminDisplayName, @AdminPasswordHash);
        SET @UserId = SCOPE_IDENTITY();
    END
    ELSE
        UPDATE Security.UserAccount
        SET PasswordHash = @AdminPasswordHash, IsActive = 1, AccessFailedCount = 0, LockoutEndUtc = NULL, MustChangePassword = 0, TempPasswordExpiresAt = NULL, ModifiedAt = SYSUTCDATETIME()
        WHERE UserId = @UserId;

    IF NOT EXISTS (SELECT 1 FROM Security.UserRole WHERE UserId = @UserId AND RoleId = @RoleId)
        INSERT INTO Security.UserRole (TenantId, UserId, RoleId) VALUES (@TenantId, @UserId, @RoleId);

    IF NOT EXISTS (SELECT 1 FROM Core.TenantSetting WHERE TenantId = @TenantId)
        INSERT INTO Core.TenantSetting (TenantId) VALUES (@TenantId);

    -- An organisation with no products yet gets every active product, so it sees every menu.
    IF NOT EXISTS (SELECT 1 FROM Core.TenantProduct WHERE TenantId = @TenantId)
        INSERT INTO Core.TenantProduct (TenantId, ProductId) SELECT @TenantId, ProductId FROM Core.Product WHERE IsActive = 1;

    IF NOT EXISTS (SELECT 1 FROM Security.Role WHERE TenantId = @TenantId AND Code = N'VIEWER')
    BEGIN
        INSERT INTO Security.Role (TenantId, Code, Name, Description, IsAdministrator, IsSystem)
        VALUES (@TenantId, N'VIEWER', N'Viewer', N'Read-only access to settings, users and logs.', 0, 1);
        INSERT INTO Security.RolePermission (TenantId, RoleId, PermissionId)
        SELECT @TenantId, SCOPE_IDENTITY(), p.PermissionId
        FROM Security.Permission AS p
        WHERE p.IsActive = 1 AND p.Module = N'Platform' AND (p.Code LIKE N'%.Read' OR p.Code LIKE N'%.View');
    END;

    -- The SYSTEM organisation also gets a Platform operator role that can manage tenants.
    IF @TenantCode = N'SYSTEM' AND NOT EXISTS (SELECT 1 FROM Security.Role WHERE TenantId = @TenantId AND Code = N'OPERATOR')
    BEGIN
        INSERT INTO Security.Role (TenantId, Code, Name, Description, IsAdministrator, IsSystem)
        VALUES (@TenantId, N'OPERATOR', N'Platform operator', N'Creates, suspends and reactivates customer organisations. Sees counts, never customer records.', 0, 1);
        INSERT INTO Security.RolePermission (TenantId, RoleId, PermissionId)
        SELECT @TenantId, SCOPE_IDENTITY(), p.PermissionId
        FROM Security.Permission AS p
        WHERE p.IsActive = 1 AND p.Code IN (N'System.Tenants.Manage', N'Platform.Logs.Read');
    END;

    IF NOT EXISTS (SELECT 1 FROM Core.NumberSequence WHERE TenantId = @TenantId AND SequenceKey = N'ASSET')
        INSERT INTO Core.NumberSequence (TenantId, SequenceKey, Pattern, Padding) VALUES (@TenantId, N'ASSET', N'AST-{YYYY}-{N}', 5);

    COMMIT;

    EXEC sys.sp_set_session_context @key = N'TenantId', @value = NULL;

    SELECT @TenantId AS TenantId, @UserId AS UserId;
END;
GO
