/*
  Exchanges a refresh token for a new one (rotation). Returns Status:
    OK            new token stored, old one revoked; also returns UserId and FamilyId
    INVALID       unknown token
    EXPIRED       token expired
    REUSED        an already-rotated token was presented: the whole family is revoked (likely theft)
    USER_INACTIVE user disabled, deleted or locked
*/
CREATE OR ALTER PROCEDURE Security.usp_RefreshToken_Rotate
    @TokenHash      BINARY(32),
    @NewTokenHash   BINARY(32),
    @NewExpiresAt   DATETIME2(3),
    @ClientIp       VARCHAR(64) = NULL,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    DECLARE @TokenId BIGINT, @TokenUserId BIGINT, @FamilyId UNIQUEIDENTIFIER, @ExpiresAt DATETIME2(3), @RevokedAt DATETIME2(3);

    BEGIN TRANSACTION;

    SELECT @TokenId = RefreshTokenId, @TokenUserId = UserId, @FamilyId = FamilyId, @ExpiresAt = ExpiresAt, @RevokedAt = RevokedAt
    FROM Security.RefreshToken WITH (UPDLOCK, HOLDLOCK)
    WHERE TokenHash = @TokenHash AND TenantId = @TenantId;

    IF @TokenId IS NULL
    BEGIN
        COMMIT;
        SELECT 'INVALID' AS Status, CAST(NULL AS BIGINT) AS UserId, CAST(NULL AS UNIQUEIDENTIFIER) AS FamilyId;
        RETURN;
    END;

    IF @RevokedAt IS NOT NULL
    BEGIN
        UPDATE Security.RefreshToken
        SET RevokedAt = @Now, RevokedReason = 'ReuseDetected'
        WHERE FamilyId = @FamilyId AND RevokedAt IS NULL;
        COMMIT;
        SELECT 'REUSED' AS Status, @TokenUserId AS UserId, @FamilyId AS FamilyId;
        RETURN;
    END;

    IF @ExpiresAt <= @Now
    BEGIN
        COMMIT;
        SELECT 'EXPIRED' AS Status, @TokenUserId AS UserId, @FamilyId AS FamilyId;
        RETURN;
    END;

    -- A deactivated or locked user, or a suspended or closed organisation, ends the session.
    IF NOT EXISTS (
        SELECT 1 FROM Security.UserAccount
        WHERE UserId = @TokenUserId AND IsActive = 1 AND IsDeleted = 0 AND (LockoutEndUtc IS NULL OR LockoutEndUtc <= @Now))
       OR NOT EXISTS (SELECT 1 FROM Core.Tenant WHERE TenantId = @TenantId AND Status = 1)
    BEGIN
        UPDATE Security.RefreshToken SET RevokedAt = @Now, RevokedReason = 'Admin'
        WHERE FamilyId = @FamilyId AND RevokedAt IS NULL;
        COMMIT;
        SELECT 'USER_INACTIVE' AS Status, @TokenUserId AS UserId, @FamilyId AS FamilyId;
        RETURN;
    END;

    INSERT INTO Security.RefreshToken (TenantId, UserId, TokenHash, FamilyId, ExpiresAt, CreatedByIp, UserAgent)
    SELECT @TenantId, @TokenUserId, @NewTokenHash, @FamilyId, @NewExpiresAt, @ClientIp, rt.UserAgent
    FROM Security.RefreshToken AS rt WHERE rt.RefreshTokenId = @TokenId;

    UPDATE Security.RefreshToken
    SET RevokedAt = @Now, RevokedReason = 'Rotated', ReplacedByTokenId = SCOPE_IDENTITY()
    WHERE RefreshTokenId = @TokenId;

    COMMIT;
    SELECT 'OK' AS Status, @TokenUserId AS UserId, @FamilyId AS FamilyId;
END;
GO
