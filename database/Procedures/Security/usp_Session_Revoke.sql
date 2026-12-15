/*
  Ends sessions. @TargetPublicId NULL = the caller. @SessionId NULL = every session of that user.
  Returns the number of tokens revoked.
*/
CREATE OR ALTER PROCEDURE Security.usp_Session_Revoke
    @TargetPublicId  UNIQUEIDENTIFIER = NULL,
    @SessionId       UNIQUEIDENTIFIER = NULL,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @Target BIGINT = CASE WHEN @TargetPublicId IS NULL THEN @UserId
        ELSE (SELECT UserId FROM Security.UserAccount WHERE TenantId = @TenantId AND PublicId = @TargetPublicId AND IsDeleted = 0) END;
    IF @Target IS NULL
        THROW 51101, 'USER_NOT_FOUND|The user was not found.', 1;

    UPDATE Security.RefreshToken
    SET RevokedAt = SYSUTCDATETIME(), RevokedReason = CASE WHEN @Target = @UserId THEN 'Logout' ELSE 'Admin' END
    WHERE UserId = @Target AND RevokedAt IS NULL AND (@SessionId IS NULL OR FamilyId = @SessionId);

    SELECT @@ROWCOUNT AS Revoked;
END;
GO
