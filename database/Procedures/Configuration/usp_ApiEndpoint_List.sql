/* Dynamic endpoints of the tenant. */
CREATE OR ALTER PROCEDURE Configuration.usp_ApiEndpoint_List
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT e.Code, e.Name, e.Description, e.PublishedVersionNo, e.IsActive,
           CAST(CASE WHEN EXISTS (SELECT 1 FROM Configuration.ApiEndpointVersion AS v WHERE v.ApiEndpointId = e.ApiEndpointId AND v.Status = 1) THEN 1 ELSE 0 END AS BIT) AS HasDraft,
           e.CreatedAt, COALESCE(e.ModifiedAt, e.CreatedAt) AS ModifiedAt
    FROM Configuration.ApiEndpoint AS e
    WHERE e.TenantId = @TenantId
    ORDER BY e.Code;
END;
GO
