/*
  Replaces a user's roles. Called by usp_User_Create and usp_User_SetRoles inside their transaction.
  Guards: roles must exist; nobody changes their own roles; a caller who is not an administrator can grant
  neither an administrator role nor any role holding a permission the caller lacks; the tenant keeps at least
  one active administrator.
*/
CREATE OR ALTER PROCEDURE Security.usp_User_ApplyRoles
    @TargetUserId   BIGINT,
    @RoleCodesJson  NVARCHAR(MAX),
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF ISJSON(@RoleCodesJson) = 0
        THROW 50101, 'INVALID_ROLES|Roles must be a JSON array of role codes.', 1;
    IF @TargetUserId = @UserId
        THROW 53102, 'OWN_ROLES|You cannot change your own roles. Ask another administrator.', 1;

    DECLARE @Wanted TABLE (Code NVARCHAR(50) PRIMARY KEY);
    INSERT INTO @Wanted (Code) SELECT DISTINCT CAST(j.value AS NVARCHAR(50)) FROM OPENJSON(@RoleCodesJson) AS j;

    DECLARE @Roles TABLE (RoleId INT PRIMARY KEY, IsAdministrator BIT);
    INSERT INTO @Roles (RoleId, IsAdministrator)
    SELECT r.RoleId, r.IsAdministrator FROM Security.Role AS r JOIN @Wanted AS w ON w.Code = r.Code
    WHERE r.TenantId = @TenantId AND r.IsDeleted = 0;
    IF (SELECT COUNT(*) FROM @Roles) <> (SELECT COUNT(*) FROM @Wanted)
        THROW 50102, 'UNKNOWN_ROLE|One or more roles do not exist.', 1;

    DECLARE @CallerIsAdmin BIT = CASE WHEN EXISTS (
        SELECT 1 FROM Security.UserRole AS ur JOIN Security.Role AS r ON r.RoleId = ur.RoleId
        WHERE ur.UserId = @UserId AND r.IsAdministrator = 1 AND r.IsDeleted = 0) THEN 1 ELSE 0 END;

    IF @CallerIsAdmin = 0
    BEGIN
        -- Only roles being added are checked: removing a role never grants anything.
        DECLARE @Added TABLE (RoleId INT PRIMARY KEY, IsAdministrator BIT);
        INSERT INTO @Added SELECT r.RoleId, r.IsAdministrator FROM @Roles AS r
        WHERE NOT EXISTS (SELECT 1 FROM Security.UserRole AS ur WHERE ur.UserId = @TargetUserId AND ur.RoleId = r.RoleId);

        IF EXISTS (SELECT 1 FROM @Added WHERE IsAdministrator = 1)
            THROW 53103, 'ROLE_ESCALATION|Only an administrator can give the Administrator role.', 1;

        IF EXISTS (
            SELECT rp.PermissionId FROM Security.RolePermission AS rp JOIN @Added AS a ON a.RoleId = rp.RoleId
            EXCEPT
            SELECT rp.PermissionId FROM Security.UserRole AS ur
            JOIN Security.Role AS r ON r.RoleId = ur.RoleId AND r.IsDeleted = 0
            JOIN Security.RolePermission AS rp ON rp.RoleId = r.RoleId
            WHERE ur.UserId = @UserId)
            THROW 53103, 'ROLE_ESCALATION|You can only give roles whose permissions you hold yourself.', 1;
    END;

    DELETE ur FROM Security.UserRole AS ur
    WHERE ur.UserId = @TargetUserId AND NOT EXISTS (SELECT 1 FROM @Roles AS r WHERE r.RoleId = ur.RoleId);

    INSERT INTO Security.UserRole (TenantId, UserId, RoleId, CreatedBy)
    SELECT @TenantId, @TargetUserId, r.RoleId, @UserId FROM @Roles AS r
    WHERE NOT EXISTS (SELECT 1 FROM Security.UserRole AS ur WHERE ur.UserId = @TargetUserId AND ur.RoleId = r.RoleId);

    EXEC Security.usp_Tenant_AssertAdministrator @TenantId = @TenantId;
END;
GO
