/* Paged form list. Result 1: rows. Result 2: total count. */
CREATE OR ALTER PROCEDURE Configuration.usp_Form_List
    @Search         NVARCHAR(100) = NULL,
    @PageNumber     INT = 1,
    @PageSize       INT = 25,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    IF @PageNumber < 1 SET @PageNumber = 1;
    IF @PageSize NOT BETWEEN 1 AND 200 SET @PageSize = 25;
    DECLARE @Pattern NVARCHAR(102) = CASE WHEN NULLIF(LTRIM(RTRIM(@Search)), N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Search)) + N'%' END;

    SELECT f.Code, f.Name, f.Description, f.Module, f.PublishedVersionNo, f.IsActive,
           CAST(CASE WHEN EXISTS (SELECT 1 FROM Configuration.FormVersion AS v WHERE v.FormId = f.FormId AND v.Status = 1) THEN 1 ELSE 0 END AS BIT) AS HasDraft,
           f.CreatedAt, COALESCE(f.ModifiedAt, f.CreatedAt) AS ModifiedAt
    FROM Configuration.Form AS f
    WHERE f.TenantId = @TenantId
      AND (@Pattern IS NULL OR f.Code LIKE @Pattern OR f.Name LIKE @Pattern)
    ORDER BY f.Name, f.FormId
    OFFSET (@PageNumber - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY;

    SELECT COUNT_BIG(*) AS Total
    FROM Configuration.Form AS f
    WHERE f.TenantId = @TenantId
      AND (@Pattern IS NULL OR f.Code LIKE @Pattern OR f.Name LIKE @Pattern);
END;
GO
