/*
  The department master as a flat, paged table (Code order), for the table view. @Search: code or name starting with it.
  Each row carries its parent, and who last changed it and when. Result 1: rows. Result 2: total.
*/
CREATE OR ALTER PROCEDURE Core.usp_Department_Table
    @Search          NVARCHAR(100) = NULL,
    @IncludeInactive BIT = 0,
    @PageNumber      INT = 1,
    @PageSize        INT = 50,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @PageNumber < 1 SET @PageNumber = 1;
    IF @PageSize NOT BETWEEN 1 AND 500 SET @PageSize = 50;
    SET @Search = NULLIF(LTRIM(RTRIM(@Search)), N'');
    DECLARE @Prefix NVARCHAR(210) = REPLACE(REPLACE(REPLACE(@Search, N'[', N'[[]'), N'_', N'[_]'), N'%', N'[%]') + N'%';

    -- Page on ids first (code order), then fetch details only for the page, row by row.
    CREATE TABLE #Page (RowNo INT IDENTITY(1,1) PRIMARY KEY, Id INT NOT NULL, Code NVARCHAR(50) NOT NULL);
    INSERT INTO #Page (Id, Code)
    SELECT x.DepartmentId, x.Code
    FROM Core.Department AS x WITH (INDEX (IX_Department_Tenant_Code))  -- covering: deep pages skip rows inside the index
    WHERE x.TenantId = @TenantId AND x.IsDeleted = 0 AND (@IncludeInactive = 1 OR x.IsActive = 1)
      AND (@Search IS NULL OR x.Code LIKE @Prefix OR x.Name LIKE @Prefix)
    ORDER BY x.Code
    OFFSET (@PageNumber - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY
    OPTION (RECOMPILE);

    SELECT x.Code, x.Name, p.Code AS ParentCode, p.Name AS ParentName, x.Depth, x.IsActive,
           CAST(CASE WHEN kid.One IS NULL THEN 0 ELSE 1 END AS BIT) AS HasChildren,
           COALESCE(mu.DisplayName, cu.DisplayName) AS ChangedBy,
           COALESCE(x.ModifiedAt, x.CreatedAt) AS ChangedAt
    FROM #Page AS pg
    INNER LOOP JOIN Core.Department AS x ON x.DepartmentId = pg.Id
    LEFT JOIN Core.Department AS p ON p.DepartmentId = x.ParentDepartmentId
    OUTER APPLY (SELECT TOP (1) 1 AS One FROM Core.Department AS c WITH (INDEX (IX_Department_Tenant_Parent))
                 WHERE c.TenantId = @TenantId AND c.ParentDepartmentId = x.DepartmentId AND c.IsDeleted = 0) AS kid
    LEFT JOIN Security.UserAccount AS mu ON mu.UserId = x.ModifiedBy
    LEFT JOIN Security.UserAccount AS cu ON cu.UserId = x.CreatedBy
    ORDER BY pg.RowNo
    OPTION (RECOMPILE, FORCE ORDER);  -- at most @PageSize rows: always seek per row, whatever the session settings

    SELECT COUNT_BIG(*) AS Total
    FROM Core.Department AS x
    WHERE x.TenantId = @TenantId AND x.IsDeleted = 0 AND (@IncludeInactive = 1 OR x.IsActive = 1)
      AND (@Search IS NULL OR x.Code LIKE @Prefix OR x.Name LIKE @Prefix)
    OPTION (RECOMPILE);
END;
GO
