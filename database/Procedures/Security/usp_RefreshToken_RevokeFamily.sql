/* Sign-out: revokes every token in the presented token's family. Unknown tokens are ignored. */
CREATE OR ALTER PROCEDURE Security.usp_RefreshToken_RevokeFamily
    @TokenHash      BINARY(32),
    @Reason         VARCHAR(30),
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    UPDATE rt
    SET RevokedAt = SYSUTCDATETIME(), RevokedReason = @Reason
    FROM Security.RefreshToken AS rt
    WHERE rt.RevokedAt IS NULL
      AND rt.FamilyId = (SELECT FamilyId FROM Security.RefreshToken WHERE TokenHash = @TokenHash AND TenantId = @TenantId);
END;
GO
