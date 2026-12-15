/*
  Step 2 of creating a customer organisation, run on a connection bound to the new tenant: settings, the
  Administrator and Viewer roles, the first administrator (temporary password, must change it within 72 hours)
  and the asset number sequence. Then the tenant becomes active. Only a tenant that is still being created
  (suspended with no users) can be provisioned.
*/
CREATE OR ALTER PROCEDURE Security.usp_Tenant_Provision
    @AdminUserName     NVARCHAR(100),
    @AdminDisplayName  NVARCHAR(200),
    @AdminEmail        NVARCHAR(256) = NULL,
    @PasswordHash      NVARCHAR(500),
    @TenantId          INT,
    @UserId            BIGINT,
    @CorrelationId     VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    SET XACT_ABORT ON;

    BEGIN TRANSACTION;
    IF NOT EXISTS (SELECT 1 FROM Core.Tenant WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND Status = 2)
       OR EXISTS (SELECT 1 FROM Security.UserAccount WHERE TenantId = @TenantId)
        THROW 52153, 'TENANT_ALREADY_PROVISIONED|This tenant already has users.', 1;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    IF NOT EXISTS (SELECT 1 FROM Core.TenantSetting WHERE TenantId = @TenantId)
        INSERT INTO Core.TenantSetting (TenantId) VALUES (@TenantId);

    INSERT INTO Security.Role (TenantId, Code, Name, Description, IsAdministrator, IsSystem, CreatedBy)
    VALUES (@TenantId, N'ADMIN', N'Administrator', N'Full access to every module and setting.', 1, 1, @UserId);
    DECLARE @AdminRoleId INT = SCOPE_IDENTITY();

    INSERT INTO Security.Role (TenantId, Code, Name, Description, IsAdministrator, IsSystem, CreatedBy)
    VALUES (@TenantId, N'VIEWER', N'Viewer', N'Read-only access to settings, users and logs.', 0, 1, @UserId);
    INSERT INTO Security.RolePermission (TenantId, RoleId, PermissionId)
    SELECT @TenantId, SCOPE_IDENTITY(), p.PermissionId
    FROM Security.Permission AS p
    WHERE p.IsActive = 1 AND p.Module = N'Platform' AND (p.Code LIKE N'%.Read' OR p.Code LIKE N'%.View');

    INSERT INTO Security.UserAccount (TenantId, UserName, NormalizedUserName, Email, DisplayName, PasswordHash,
        MustChangePassword, TempPasswordExpiresAt, CreatedBy, CreatedAt)
    VALUES (@TenantId, @AdminUserName, UPPER(@AdminUserName), @AdminEmail, @AdminDisplayName, @PasswordHash,
        1, DATEADD(HOUR, 72, @Now), @UserId, @Now);
    DECLARE @AdminId BIGINT = SCOPE_IDENTITY();
    INSERT INTO Security.UserRole (TenantId, UserId, RoleId, CreatedBy) VALUES (@TenantId, @AdminId, @AdminRoleId, @UserId);

    IF NOT EXISTS (SELECT 1 FROM Core.NumberSequence WHERE TenantId = @TenantId AND SequenceKey = N'ASSET')
        INSERT INTO Core.NumberSequence (TenantId, SequenceKey, Pattern, Padding) VALUES (@TenantId, N'ASSET', N'AST-{YYYY}-{N}', 5);

    UPDATE Core.Tenant SET Status = 1, ModifiedBy = @UserId, ModifiedAt = @Now WHERE TenantId = @TenantId;
    COMMIT;
END;
GO
