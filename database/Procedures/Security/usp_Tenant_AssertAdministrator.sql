/* Throws unless the tenant still has an active user holding an administrator role. Used inside other procedures' transactions. */
CREATE OR ALTER PROCEDURE Security.usp_Tenant_AssertAdministrator
    @TenantId INT
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF NOT EXISTS (
        SELECT 1
        FROM Security.UserAccount AS u WITH (UPDLOCK, HOLDLOCK)
        JOIN Security.UserRole AS ur ON ur.UserId = u.UserId
        JOIN Security.Role AS r ON r.RoleId = ur.RoleId
        WHERE u.TenantId = @TenantId AND u.IsActive = 1 AND u.IsDeleted = 0 AND r.IsAdministrator = 1 AND r.IsDeleted = 0)
        THROW 52101, 'LAST_ADMINISTRATOR|The organisation must keep at least one active administrator.', 1;
END;
GO
