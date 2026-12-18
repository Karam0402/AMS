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

    -- Inactive, deleted or locked users, and users of a suspended organisation, hold no permissions,
    -- so a deactivation or suspension takes effect on the next request.
    IF NOT EXISTS (SELECT 1 FROM Core.Tenant WHERE TenantId = @TenantId AND Status = 1)
        RETURN;
    IF NOT EXISTS (SELECT 1 FROM Security.UserAccount WHERE UserId = @TargetUserId AND IsActive = 1 AND IsDeleted = 0
                   AND (LockoutEndUtc IS NULL OR LockoutEndUtc <= SYSUTCDATETIME()))
        RETURN;

    IF EXISTS (
        SELECT 1
        FROM Security.UserRole AS ur
        JOIN Security.Role AS r ON r.RoleId = ur.RoleId
        WHERE ur.UserId = @TargetUserId AND r.IsAdministrator = 1 AND r.IsDeleted = 0)
    BEGIN
        -- Administrators hold every permission, except System.* outside the SYSTEM organisation.
        DECLARE @IsSystemTenant BIT = CASE WHEN EXISTS (SELECT 1 FROM Core.Tenant WHERE TenantId = @TenantId AND Code = N'SYSTEM') THEN 1 ELSE 0 END;
        SELECT p.Code FROM Security.Permission AS p
        WHERE p.IsActive = 1 AND (LEFT(p.Code, 7) <> N'System.' OR @IsSystemTenant = 1);
        RETURN;
    END;

    -- Every role's product levels and single permissions, combined: for each product the highest level wins.
    SELECT DISTINCT p.Code
    FROM Security.UserRole AS ur
    JOIN Security.Role AS r ON r.RoleId = ur.RoleId AND r.IsDeleted = 0
    CROSS APPLY Security.fn_RolePermissionIds(r.RoleId) AS rp
    JOIN Security.Permission AS p ON p.PermissionId = rp.PermissionId AND p.IsActive = 1
    WHERE ur.UserId = @TargetUserId
      AND (LEFT(p.Code, 7) <> N'System.' OR EXISTS (SELECT 1 FROM Core.Tenant WHERE TenantId = @TenantId AND Code = N'SYSTEM'));
END;
GO
