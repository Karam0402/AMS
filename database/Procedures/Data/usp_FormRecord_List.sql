/* Paged records of a form, newest first. @Search matches the record number and the form's searchable fields. Result 1: rows. Result 2: total. */
CREATE OR ALTER PROCEDURE Data.usp_FormRecord_List
    @FormCode       NVARCHAR(30),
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

    DECLARE @FormId INT = (SELECT FormId FROM Configuration.Form WHERE TenantId = @TenantId AND Code = @FormCode);
    IF @FormId IS NULL
        THROW 51021, 'FORM_NOT_FOUND|The form was not found.', 1;

    IF @PageNumber < 1 SET @PageNumber = 1;
    IF @PageSize NOT BETWEEN 1 AND 200 SET @PageSize = 25;
    DECLARE @Pattern NVARCHAR(102) = CASE WHEN NULLIF(LTRIM(RTRIM(@Search)), N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Search)) + N'%' END;

    SELECT r.PublicId AS Id, r.RecordNo, @FormCode AS FormCode, r.FormVersionNo, r.DataJson,
           r.CreatedAt, r.CreatedBy, cu.DisplayName AS CreatedByName,
           r.ModifiedAt, r.ModifiedBy, mu.DisplayName AS ModifiedByName, r.RowVer
    FROM Data.FormRecord AS r
    LEFT JOIN Security.UserAccount AS cu ON cu.UserId = r.CreatedBy
    LEFT JOIN Security.UserAccount AS mu ON mu.UserId = r.ModifiedBy
    WHERE r.TenantId = @TenantId AND r.FormId = @FormId AND r.IsDeleted = 0
      AND (@Pattern IS NULL OR r.RecordNo LIKE @Pattern
           OR EXISTS (SELECT 1 FROM Data.FormRecordIndex AS x WHERE x.RecordId = r.RecordId AND x.ValueText LIKE @Pattern))
    ORDER BY r.RecordId DESC
    OFFSET (@PageNumber - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY;

    SELECT COUNT_BIG(*) AS Total
    FROM Data.FormRecord AS r
    WHERE r.TenantId = @TenantId AND r.FormId = @FormId AND r.IsDeleted = 0
      AND (@Pattern IS NULL OR r.RecordNo LIKE @Pattern
           OR EXISTS (SELECT 1 FROM Data.FormRecordIndex AS x WHERE x.RecordId = r.RecordId AND x.ValueText LIKE @Pattern));
END;
GO
