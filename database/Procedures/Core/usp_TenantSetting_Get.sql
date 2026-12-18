/* The tenant's settings: regional formats, password and lockout rules, log retention. */
CREATE OR ALTER PROCEDURE Core.usp_TenantSetting_Get
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    IF NOT EXISTS (SELECT 1 FROM Core.TenantSetting WHERE TenantId = @TenantId)
        INSERT INTO Core.TenantSetting (TenantId) VALUES (@TenantId);

    SELECT TimeZone, DateFormat, CurrencyCode, LanguageCode, PasswordMinLength, PasswordHistoryCount, MaxFailedAttempts, LockoutMinutes,
           ApiLogRetentionDays, SecurityLogRetentionDays, AuditRetentionDays, RowVer
    FROM Core.TenantSetting WHERE TenantId = @TenantId;
END;
GO
