/* System scope. Tenants the maintenance and ticket background jobs look after (active only). */
CREATE OR ALTER PROCEDURE Maintenance.usp_Job_Tenants
    @CorrelationId  VARCHAR(64) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TenantId, Code FROM Core.Tenant WHERE Status = 1 ORDER BY TenantId;
END;
GO
