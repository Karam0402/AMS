/*
  One level of the department tree, paged: the children of @ParentCode, or the top level when it is null.
  Result 1: rows with HasChildren. Result 2: total count at this level.
*/
CREATE OR ALTER PROCEDURE Core.usp_Department_Children
    @ParentCode      NVARCHAR(50) = NULL,
    @IncludeInactive BIT = 0,
    @PageNumber      INT = 1,
    @PageSize        INT = 100,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @PageNumber < 1 SET @PageNumber = 1;
    IF @PageSize NOT BETWEEN 1 AND 500 SET @PageSize = 100;

    DECLARE @ParentId INT = NULL;
    IF @ParentCode IS NOT NULL
    BEGIN
        SET @ParentId = (SELECT DepartmentId FROM Core.Department WHERE TenantId = @TenantId AND Code = @ParentCode AND IsDeleted = 0);
        IF @ParentId IS NULL
            THROW 51401, 'DEPARTMENT_NOT_FOUND|The department was not found.', 1;
    END;

    -- Page on the narrow index first, then look up children only for the rows on the page.
    WITH Page AS (
        SELECT x.DepartmentId, x.Name
        FROM Core.Department AS x
        WHERE x.TenantId = @TenantId AND x.IsDeleted = 0
          AND ((@ParentId IS NULL AND x.ParentDepartmentId IS NULL) OR x.ParentDepartmentId = @ParentId)
          AND (@IncludeInactive = 1 OR x.IsActive = 1)
        ORDER BY x.Name, x.DepartmentId  -- the index order, so no sort of the whole level
        OFFSET (@PageNumber - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY
    )
    SELECT x.Code, x.Name, x.Depth, x.IsActive,
           CAST(CASE WHEN EXISTS (SELECT 1 FROM Core.Department AS c WHERE c.TenantId = @TenantId AND c.ParentDepartmentId = x.DepartmentId AND c.IsDeleted = 0
                                  AND (@IncludeInactive = 1 OR c.IsActive = 1)) THEN 1 ELSE 0 END AS BIT) AS HasChildren
    FROM Page AS pg
    JOIN Core.Department AS x ON x.DepartmentId = pg.DepartmentId
    ORDER BY pg.Name, pg.DepartmentId
    OPTION (RECOMPILE);  -- folds the null-parent test so the (TenantId, Parent, Name) index is used

    SELECT COUNT_BIG(*) AS Total
    FROM Core.Department AS x
    WHERE x.TenantId = @TenantId AND x.IsDeleted = 0
      AND ((@ParentId IS NULL AND x.ParentDepartmentId IS NULL) OR x.ParentDepartmentId = @ParentId)
      AND (@IncludeInactive = 1 OR x.IsActive = 1)
    OPTION (RECOMPILE);
END;
GO
