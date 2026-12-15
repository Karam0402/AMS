/*
  The permission catalogue a tenant can see and grant.
  System.* permissions are visible only in the SYSTEM tenant. Form.{CODE}.* and Dyn.{CODE}.Execute permissions are
  visible only when the tenant has a form or endpoint with that exact code (codes contain '_', so no LIKE matching).
*/
CREATE OR ALTER PROCEDURE Security.usp_Permission_List
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @IsSystemTenant BIT = CASE WHEN EXISTS (SELECT 1 FROM Core.Tenant WHERE TenantId = @TenantId AND Code = N'SYSTEM') THEN 1 ELSE 0 END;

    SELECT p.Code, p.Module, p.Description
    FROM Security.Permission AS p
    WHERE p.IsActive = 1
      AND (LEFT(p.Code, 7) <> N'System.' OR @IsSystemTenant = 1)
      AND (LEFT(p.Code, 5) <> N'Form.'
           OR EXISTS (SELECT 1 FROM Configuration.Form AS f
                      WHERE f.TenantId = @TenantId AND LEFT(p.Code, LEN(f.Code) + 6) = N'Form.' + f.Code + N'.'))
      AND (LEFT(p.Code, 4) <> N'Dyn.'
           OR EXISTS (SELECT 1 FROM Configuration.ApiEndpoint AS e
                      WHERE e.TenantId = @TenantId AND p.Code = N'Dyn.' + e.Code + N'.Execute'))
    ORDER BY p.Module, p.Code;
END;
GO
