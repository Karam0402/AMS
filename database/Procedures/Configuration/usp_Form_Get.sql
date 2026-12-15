/* One form. Result 1: the form (no row if not found). Result 2: its versions, newest first. */
CREATE OR ALTER PROCEDURE Configuration.usp_Form_Get
    @FormCode       NVARCHAR(30),
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @FormId INT = (SELECT FormId FROM Configuration.Form WHERE TenantId = @TenantId AND Code = @FormCode);

    SELECT f.Code, f.Name, f.Description, f.Module, f.PublishedVersionNo, f.IsActive,
           CAST(CASE WHEN EXISTS (SELECT 1 FROM Configuration.FormVersion AS v WHERE v.FormId = f.FormId AND v.Status = 1) THEN 1 ELSE 0 END AS BIT) AS HasDraft,
           f.CreatedAt, COALESCE(f.ModifiedAt, f.CreatedAt) AS ModifiedAt
    FROM Configuration.Form AS f
    WHERE f.FormId = @FormId;

    SELECT v.VersionNo,
           CASE v.Status WHEN 1 THEN 'Draft' WHEN 2 THEN 'Published' ELSE 'Retired' END AS Status,
           v.CreatedAt, v.CreatedBy, COALESCE(v.ModifiedAt, v.CreatedAt) AS ModifiedAt, v.PublishedAt, v.PublishedBy
    FROM Configuration.FormVersion AS v
    WHERE v.FormId = @FormId
    ORDER BY v.VersionNo DESC;
END;
GO
