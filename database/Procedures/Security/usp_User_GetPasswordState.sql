/* For a password change: the current hash, recent hashes and the tenant's password rules. Result 1: user and rules. Result 2: recent hashes. */
CREATE OR ALTER PROCEDURE Security.usp_User_GetPasswordState
    @TargetUserId   BIGINT,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @HistoryCount INT = ISNULL((SELECT PasswordHistoryCount FROM Core.TenantSetting WHERE TenantId = @TenantId), 5);

    SELECT u.UserName, u.PasswordHash, u.MustChangePassword,
           ISNULL(s.PasswordMinLength, 10) AS PasswordMinLength, @HistoryCount AS PasswordHistoryCount
    FROM Security.UserAccount AS u
    LEFT JOIN Core.TenantSetting AS s ON s.TenantId = u.TenantId
    WHERE u.UserId = @TargetUserId AND u.TenantId = @TenantId AND u.IsDeleted = 0;

    SELECT TOP (@HistoryCount) h.PasswordHash
    FROM Security.PasswordHistory AS h
    WHERE h.UserId = @TargetUserId
    ORDER BY h.CreatedAt DESC, h.PasswordHistoryId DESC;
END;
GO
