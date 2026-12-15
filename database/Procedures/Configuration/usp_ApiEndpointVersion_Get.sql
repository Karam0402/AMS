/* An endpoint version's definition. @Which: 'published' (default), 'draft', or 'number' with @VersionNo. */
CREATE OR ALTER PROCEDURE Configuration.usp_ApiEndpointVersion_Get
    @EndpointCode   NVARCHAR(50),
    @Which          VARCHAR(10) = 'published',
    @VersionNo      INT = NULL,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT e.Code AS EndpointCode, e.Name, e.Description, e.IsActive, v.VersionNo,
           CASE v.Status WHEN 1 THEN 'Draft' WHEN 2 THEN 'Published' ELSE 'Retired' END AS Status,
           v.DefinitionJson, v.RowVer, v.PublishedAt
    FROM Configuration.ApiEndpoint AS e
    JOIN Configuration.ApiEndpointVersion AS v ON v.ApiEndpointId = e.ApiEndpointId
    WHERE e.TenantId = @TenantId
      AND e.Code = @EndpointCode
      AND (   (@Which = 'published' AND v.Status = 2)
           OR (@Which = 'draft' AND v.Status = 1)
           OR (@Which = 'number' AND v.VersionNo = @VersionNo));
END;
GO
