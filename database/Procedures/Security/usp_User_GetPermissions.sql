/* Permission codes for a user. Members of an administrator role receive every active permission. */
CREATE OR ALTER PROCEDURE Security.usp_User_GetPermissions
    @TargetUserId   BIGINT,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    -- Inactive, deleted or locked users hold no permissions, so a deactivation takes effect on the next request.
    IF NOT EXISTS (SELECT 1 FROM Security.UserAccount WHERE UserId = @TargetUserId AND IsActive = 1 AND IsDeleted = 0
                   AND (LockoutEndUtc IS NULL OR LockoutEndUtc <= SYSUTCDATETIME()))
        RETURN;

    IF EXISTS (
        SELECT 1
        FROM Security.UserRole AS ur
        JOIN Security.Role AS r ON r.RoleId = ur.RoleId
        WHERE ur.UserId = @TargetUserId AND r.IsAdministrator = 1 AND r.IsDeleted = 0)
    BEGIN
        SELECT p.Code FROM Security.Permission AS p WHERE p.IsActive = 1;
        RETURN;
    END;

    SELECT DISTINCT p.Code
    FROM Security.UserRole AS ur
    JOIN Security.Role AS r ON r.RoleId = ur.RoleId AND r.IsDeleted = 0
    JOIN Security.RolePermission AS rp ON rp.RoleId = r.RoleId
    JOIN Security.Permission AS p ON p.PermissionId = rp.PermissionId AND p.IsActive = 1
    WHERE ur.UserId = @TargetUserId;
END;
GO
