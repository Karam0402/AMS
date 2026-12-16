/*
  Counts for the connection's own tenant: users, departments, locations and form records. Never returns records.
  The Platform operator screen calls it once per tenant on a connection bound to that tenant.
*/
CREATE OR ALTER PROCEDURE Core.usp_Tenant_Usage
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT
        (SELECT COUNT_BIG(*) FROM Security.UserAccount WHERE TenantId = @TenantId AND IsDeleted = 0 AND IsActive = 1) AS ActiveUsers,
        (SELECT COUNT_BIG(*) FROM Core.Department WHERE TenantId = @TenantId AND IsDeleted = 0) AS Departments,
        (SELECT COUNT_BIG(*) FROM Core.Location WHERE TenantId = @TenantId AND IsDeleted = 0) AS Locations,
        (SELECT COUNT_BIG(*) FROM Data.FormRecord WHERE TenantId = @TenantId AND IsDeleted = 0) AS FormRecords,
        (SELECT MAX(LastLoginAt) FROM Security.UserAccount WHERE TenantId = @TenantId) AS LastSignInAt;
END;
GO
