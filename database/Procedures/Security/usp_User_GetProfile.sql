/* Result 1: the user. Result 2: the user's roles. */
CREATE OR ALTER PROCEDURE Security.usp_User_GetProfile
    @TargetUserId   BIGINT,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT u.UserId, u.PublicId, u.UserName, u.DisplayName, u.Email, u.Phone, u.IsActive, u.LastLoginAt, u.MustChangePassword,
           t.TenantId, t.Code AS TenantCode, t.Name AS TenantName
    FROM Security.UserAccount AS u
    JOIN Core.Tenant AS t ON t.TenantId = u.TenantId
    WHERE u.UserId = @TargetUserId AND u.IsDeleted = 0;

    SELECT r.RoleId, r.Code, r.Name
    FROM Security.UserRole AS ur
    JOIN Security.Role AS r ON r.RoleId = ur.RoleId AND r.IsDeleted = 0
    WHERE ur.UserId = @TargetUserId
    ORDER BY r.Name;
END;
GO
