CREATE OR ALTER PROCEDURE Security.usp_RefreshToken_Create
    @TargetUserId   BIGINT,
    @TokenHash      BINARY(32),
    @FamilyId       UNIQUEIDENTIFIER,
    @ExpiresAt      DATETIME2(3),
    @ClientIp       VARCHAR(64) = NULL,
    @UserAgent      NVARCHAR(300) = NULL,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    INSERT INTO Security.RefreshToken (TenantId, UserId, TokenHash, FamilyId, ExpiresAt, CreatedByIp, UserAgent)
    VALUES (@TenantId, @TargetUserId, @TokenHash, @FamilyId, @ExpiresAt, @ClientIp, LEFT(@UserAgent, 300));
END;
GO
