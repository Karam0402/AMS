/* Ends a lockout early. */
CREATE OR ALTER PROCEDURE Security.usp_User_Unlock
    @TargetPublicId  UNIQUEIDENTIFIER,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    UPDATE Security.UserAccount
    SET AccessFailedCount = 0, LockoutEndUtc = NULL, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
    WHERE TenantId = @TenantId AND PublicId = @TargetPublicId AND IsDeleted = 0;
    IF @@ROWCOUNT = 0
        THROW 51101, 'USER_NOT_FOUND|The user was not found.', 1;
END;
GO
