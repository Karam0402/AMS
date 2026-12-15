/* One endpoint. Result 1: the endpoint (no row if not found). Result 2: its versions, newest first. */
CREATE OR ALTER PROCEDURE Configuration.usp_ApiEndpoint_Get
    @EndpointCode   NVARCHAR(50),
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @Id INT = (SELECT ApiEndpointId FROM Configuration.ApiEndpoint WHERE TenantId = @TenantId AND Code = @EndpointCode);

    SELECT e.Code, e.Name, e.Description, e.PublishedVersionNo, e.IsActive,
           CAST(CASE WHEN EXISTS (SELECT 1 FROM Configuration.ApiEndpointVersion AS v WHERE v.ApiEndpointId = e.ApiEndpointId AND v.Status = 1) THEN 1 ELSE 0 END AS BIT) AS HasDraft,
           e.CreatedAt, COALESCE(e.ModifiedAt, e.CreatedAt) AS ModifiedAt
    FROM Configuration.ApiEndpoint AS e
    WHERE e.ApiEndpointId = @Id;

    SELECT v.VersionNo,
           CASE v.Status WHEN 1 THEN 'Draft' WHEN 2 THEN 'Published' ELSE 'Retired' END AS Status,
           v.CreatedAt, v.CreatedBy, COALESCE(v.ModifiedAt, v.CreatedAt) AS ModifiedAt, v.PublishedAt, v.PublishedBy
    FROM Configuration.ApiEndpointVersion AS v
    WHERE v.ApiEndpointId = @Id
    ORDER BY v.VersionNo DESC;
END;
GO
