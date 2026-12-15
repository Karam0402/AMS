/*
  Sets the caller's new password (already checked against the rules and history by the API), keeps the old hash in
  the history, clears the change-required flag and ends every other session. @KeepFamilyId is the current session.
*/
CREATE OR ALTER PROCEDURE Security.usp_User_ChangePassword
    @NewPasswordHash  NVARCHAR(500),
    @KeepFamilyId     UNIQUEIDENTIFIER = NULL,
    @TenantId         INT,
    @UserId           BIGINT,
    @CorrelationId    VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    BEGIN TRANSACTION;

    DECLARE @OldHash NVARCHAR(500) = (SELECT PasswordHash FROM Security.UserAccount WITH (UPDLOCK, HOLDLOCK)
                                      WHERE UserId = @UserId AND TenantId = @TenantId AND IsDeleted = 0);
    IF @OldHash IS NOT NULL
        INSERT INTO Security.PasswordHistory (TenantId, UserId, PasswordHash) VALUES (@TenantId, @UserId, @OldHash);

    UPDATE Security.UserAccount
    SET PasswordHash = @NewPasswordHash, MustChangePassword = 0, TempPasswordExpiresAt = NULL, PasswordChangedAt = @Now,
        ModifiedBy = @UserId, ModifiedAt = @Now
    WHERE UserId = @UserId AND TenantId = @TenantId;

    UPDATE Security.RefreshToken SET RevokedAt = @Now, RevokedReason = 'Logout'
    WHERE UserId = @UserId AND RevokedAt IS NULL AND (@KeepFamilyId IS NULL OR FamilyId <> @KeepFamilyId);

    -- Keep the history short: only the most recent 24 hashes are ever needed.
    DELETE h FROM Security.PasswordHistory AS h
    WHERE h.UserId = @UserId
      AND h.PasswordHistoryId NOT IN (SELECT TOP (24) x.PasswordHistoryId FROM Security.PasswordHistory AS x
                                      WHERE x.UserId = @UserId ORDER BY x.CreatedAt DESC, x.PasswordHistoryId DESC);
    COMMIT;
END;
GO
