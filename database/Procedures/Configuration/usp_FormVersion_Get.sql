/*
  A form version's full definition, used by the renderer and the builder.
  @Which: 'published' (default), 'draft', or 'number' with @VersionNo. No row when it does not exist.
*/
CREATE OR ALTER PROCEDURE Configuration.usp_FormVersion_Get
    @FormCode       NVARCHAR(30),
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

    SELECT f.Code AS FormCode, f.Name AS FormName, f.Description AS FormDescription, f.Module,
           v.VersionNo,
           CASE v.Status WHEN 1 THEN 'Draft' WHEN 2 THEN 'Published' ELSE 'Retired' END AS Status,
           v.DefinitionJson, v.RowVer, v.PublishedAt
    FROM Configuration.Form AS f
    JOIN Configuration.FormVersion AS v ON v.FormId = f.FormId
    WHERE f.TenantId = @TenantId
      AND f.Code = @FormCode
      AND (   (@Which = 'published' AND v.Status = 2)
           OR (@Which = 'draft' AND v.Status = 1)
           OR (@Which = 'number' AND v.VersionNo = @VersionNo));
END;
GO
