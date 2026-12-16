/* System scope. Tenants whose logs the nightly clean-up looks after: active and suspended (closed tenants keep everything). */
CREATE OR ALTER PROCEDURE Logging.usp_Retention_Tenants
    @CorrelationId  VARCHAR(64) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TenantId, Code FROM Core.Tenant WHERE Status IN (1, 2) ORDER BY TenantId;
END;
GO
