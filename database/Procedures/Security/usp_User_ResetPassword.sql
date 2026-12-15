/*
  An administrator sets a temporary password (valid 72 hours). The user must change it at the next sign-in.
  Clears any lockout and ends all the user's sessions.
*/
CREATE OR ALTER PROCEDURE Security.usp_User_ResetPassword
    @TargetPublicId  UNIQUEIDENTIFIER,
    @PasswordHash    NVARCHAR(500),
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    BEGIN TRANSACTION;
    DECLARE @Target BIGINT = (SELECT UserId FROM Security.UserAccount WITH (UPDLOCK, HOLDLOCK)
                              WHERE TenantId = @TenantId AND PublicId = @TargetPublicId AND IsDeleted = 0);
    IF @Target IS NULL
        THROW 51101, 'USER_NOT_FOUND|The user was not found.', 1;
    IF @Target = @UserId
        THROW 53104, 'OWN_ACCOUNT|Use Change password for your own account.', 1;

    UPDATE Security.UserAccount
    SET PasswordHash = @PasswordHash, MustChangePassword = 1, TempPasswordExpiresAt = DATEADD(HOUR, 72, @Now),
        AccessFailedCount = 0, LockoutEndUtc = NULL, SecurityStamp = NEWID(), ModifiedBy = @UserId, ModifiedAt = @Now
    WHERE UserId = @Target;

    UPDATE Security.RefreshToken SET RevokedAt = @Now, RevokedReason = 'Admin'
    WHERE UserId = @Target AND RevokedAt IS NULL;

    DECLARE @EntityId NVARCHAR(64) = CONVERT(NVARCHAR(64), @TargetPublicId);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Platform', @EntityType = N'User', @EntityId = @EntityId, @Action = 'Update',
        @OldValues = NULL, @NewValues = N'{"password":"reset by administrator"}', @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
END;
GO
