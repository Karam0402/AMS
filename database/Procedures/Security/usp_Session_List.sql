/*
  Active sessions (refresh-token families) of a user: @TargetPublicId, or the caller when NULL.
  A session is active while its newest token is neither revoked nor expired.
*/
CREATE OR ALTER PROCEDURE Security.usp_Session_List
    @TargetPublicId  UNIQUEIDENTIFIER = NULL,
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

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    WITH families AS (
        SELECT rt.FamilyId, MIN(rt.CreatedAt) AS StartedAt, MAX(rt.CreatedAt) AS LastUsedAt, MAX(rt.ExpiresAt) AS ExpiresAt
        FROM Security.RefreshToken AS rt
        WHERE rt.UserId = @Target
        GROUP BY rt.FamilyId
        HAVING SUM(CASE WHEN rt.RevokedAt IS NULL AND rt.ExpiresAt > @Now THEN 1 ELSE 0 END) > 0)
    SELECT f.FamilyId AS SessionId, f.StartedAt, f.LastUsedAt, f.ExpiresAt, latest.CreatedByIp AS ClientIp, latest.UserAgent
    FROM families AS f
    CROSS APPLY (SELECT TOP (1) rt.CreatedByIp, rt.UserAgent FROM Security.RefreshToken AS rt
                 WHERE rt.FamilyId = f.FamilyId ORDER BY rt.CreatedAt DESC, rt.RefreshTokenId DESC) AS latest
    ORDER BY f.LastUsedAt DESC;
END;
GO
