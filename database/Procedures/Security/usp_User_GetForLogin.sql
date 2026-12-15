/* The account and the tenant's lockout limits for a sign-in attempt. */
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
           u.IsActive, u.AccessFailedCount, u.LockoutEndUtc, u.MustChangePassword, u.TempPasswordExpiresAt,
           ISNULL(s.MaxFailedAttempts, 5) AS MaxFailedAttempts, ISNULL(s.LockoutMinutes, 15) AS LockoutMinutes
    FROM Security.UserAccount AS u
    LEFT JOIN Core.TenantSetting AS s ON s.TenantId = u.TenantId
    WHERE u.TenantId = @TenantId
      AND u.NormalizedUserName = @NormalizedUserName
      AND u.IsDeleted = 0;
END;
GO
