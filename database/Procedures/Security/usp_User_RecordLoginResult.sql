/* Records a sign-in attempt: resets counters on success, counts failures and locks the account after too many. */
CREATE OR ALTER PROCEDURE Security.usp_User_RecordLoginResult
    @TargetUserId       BIGINT,
    @Succeeded          BIT,
    @MaxFailedAttempts  INT,
    @LockoutMinutes     INT,
    @NewPasswordHash    NVARCHAR(500) = NULL,
    @TenantId           INT,
    @UserId             BIGINT,
    @CorrelationId      VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();

    IF @Succeeded = 1
        UPDATE Security.UserAccount
        SET AccessFailedCount = 0,
            LockoutEndUtc = NULL,
            LastLoginAt = @Now,
            PasswordHash = COALESCE(@NewPasswordHash, PasswordHash)
        WHERE UserId = @TargetUserId AND TenantId = @TenantId;
    ELSE
        UPDATE Security.UserAccount
        SET AccessFailedCount = CASE WHEN AccessFailedCount + 1 >= @MaxFailedAttempts THEN 0 ELSE AccessFailedCount + 1 END,
            LockoutEndUtc = CASE WHEN AccessFailedCount + 1 >= @MaxFailedAttempts THEN DATEADD(MINUTE, @LockoutMinutes, @Now) ELSE LockoutEndUtc END
        WHERE UserId = @TargetUserId AND TenantId = @TenantId;

    SELECT AccessFailedCount, LockoutEndUtc
    FROM Security.UserAccount
    WHERE UserId = @TargetUserId AND TenantId = @TenantId;
END;
GO
