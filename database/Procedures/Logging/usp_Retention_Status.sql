/* The caller's tenant: its time zone, retention periods, and the last local date the clean-up finished. */
CREATE OR ALTER PROCEDURE Logging.usp_Retention_Status
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT ISNULL(s.TimeZone, N'India Standard Time') AS TimeZone,
           ISNULL(s.ApiLogRetentionDays, 90) AS ApiLogRetentionDays,
           ISNULL(s.SecurityLogRetentionDays, 365) AS SecurityLogRetentionDays,
           ISNULL(s.AuditRetentionDays, 2555) AS AuditRetentionDays,
           (SELECT MAX(r.RunDate) FROM Logging.RetentionRun r WHERE r.TenantId = @TenantId AND r.Status = 'Completed') AS LastRunDate
    FROM (SELECT @TenantId AS TenantId) t
    LEFT JOIN Core.TenantSetting s ON s.TenantId = t.TenantId;

    SELECT TOP (14) RunDate, StartedAt, EndedAt, ApiRows, DbRows, ClientRows, SecurityRows, AuditRows, Status, ErrorMessage
    FROM Logging.RetentionRun WHERE TenantId = @TenantId ORDER BY RunDate DESC;
END;
GO
