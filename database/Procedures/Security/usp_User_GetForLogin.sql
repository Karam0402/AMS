CREATE OR ALTER PROCEDURE Security.usp_User_GetForLogin
    @NormalizedUserName NVARCHAR(100),
    @TenantId           INT,
    @UserId             BIGINT,
    @CorrelationId      VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT u.UserId, u.PublicId, u.TenantId, u.UserName, u.DisplayName, u.Email, u.PasswordHash,
           u.IsActive, u.AccessFailedCount, u.LockoutEndUtc
    FROM Security.UserAccount AS u
    WHERE u.TenantId = @TenantId
      AND u.NormalizedUserName = @NormalizedUserName
      AND u.IsDeleted = 0;
END;
GO
