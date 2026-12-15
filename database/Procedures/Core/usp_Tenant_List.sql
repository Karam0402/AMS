/* All customer organisations, for the Platform operator. SYSTEM organisation only. Counts come from usp_Tenant_Usage. */
CREATE OR ALTER PROCEDURE Core.usp_Tenant_List
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF NOT EXISTS (SELECT 1 FROM Core.Tenant WHERE TenantId = @TenantId AND Code = N'SYSTEM')
        THROW 53150, 'SYSTEM_ONLY|Only the SYSTEM organisation can manage tenants.', 1;

    SELECT t.TenantId, t.Code, t.Name, t.Status, t.CreatedAt, t.ModifiedAt
    FROM Core.Tenant AS t
    ORDER BY CASE WHEN t.Code = N'SYSTEM' THEN 0 ELSE 1 END, t.Name;
END;
GO
