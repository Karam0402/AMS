/*
  The location master as a flat, paged table sorted by @SortBy (code, name, parent, type, active, changed; @SortDesc for newest/Z first), for the table view. @Search: code or name starting with it.
  Each row carries its parent, and who last changed it and when. Result 1: rows. Result 2: total.
*/
CREATE OR ALTER PROCEDURE Core.usp_Location_Table
    @Search          NVARCHAR(100) = NULL,
    @IncludeInactive BIT = 0,
    @PageNumber      INT = 1,
    @PageSize        INT = 50,
    @SortBy          VARCHAR(20) = 'code',
    @SortDesc        BIT = 0,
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

    -- Page on ids first (in the chosen order), then fetch details only for the page, row by row.
    CREATE TABLE #Page (RowNo INT IDENTITY(1,1) PRIMARY KEY, Id INT NOT NULL, Code NVARCHAR(50) NOT NULL);
    -- Code and name sorts walk their covering indexes (deep pages skip rows inside the index); other columns sort.
    IF @SortBy = 'name' AND @SortDesc = 0
        INSERT INTO #Page (Id, Code)
        SELECT x.LocationId, x.Code
        FROM Core.Location AS x WITH (INDEX (IX_Location_Tenant_Name))
        WHERE x.TenantId = @TenantId AND x.IsDeleted = 0 AND (@IncludeInactive = 1 OR x.IsActive = 1)
          AND (@Search IS NULL OR x.Code LIKE @Prefix OR x.Name LIKE @Prefix)
        ORDER BY x.Name, x.LocationId
        OFFSET (@PageNumber - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY
        OPTION (RECOMPILE);
    ELSE IF @SortBy = 'name'
        INSERT INTO #Page (Id, Code)
        SELECT x.LocationId, x.Code
        FROM Core.Location AS x WITH (INDEX (IX_Location_Tenant_Name))
        WHERE x.TenantId = @TenantId AND x.IsDeleted = 0 AND (@IncludeInactive = 1 OR x.IsActive = 1)
          AND (@Search IS NULL OR x.Code LIKE @Prefix OR x.Name LIKE @Prefix)
        ORDER BY x.Name DESC, x.LocationId DESC
        OFFSET (@PageNumber - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY
        OPTION (RECOMPILE);
    ELSE IF @SortBy IN ('parent', 'type', 'active', 'changed')
        INSERT INTO #Page (Id, Code)
        SELECT x.LocationId, x.Code
        FROM Core.Location AS x
        LEFT JOIN Core.Location AS p ON p.LocationId = x.ParentLocationId
        WHERE x.TenantId = @TenantId AND x.IsDeleted = 0 AND (@IncludeInactive = 1 OR x.IsActive = 1)
          AND (@Search IS NULL OR x.Code LIKE @Prefix OR x.Name LIKE @Prefix)
        ORDER BY CASE WHEN @SortBy = 'parent' AND @SortDesc = 0 THEN p.Name END ASC,
                 CASE WHEN @SortBy = 'parent' AND @SortDesc = 1 THEN p.Name END DESC,
                 CASE WHEN @SortBy = 'type' AND @SortDesc = 0 THEN x.LocationType END ASC,
                 CASE WHEN @SortBy = 'type' AND @SortDesc = 1 THEN x.LocationType END DESC,
                 CASE WHEN @SortBy = 'active' AND @SortDesc = 0 THEN x.IsActive END ASC,
                 CASE WHEN @SortBy = 'active' AND @SortDesc = 1 THEN x.IsActive END DESC,
                 CASE WHEN @SortBy = 'changed' AND @SortDesc = 0 THEN COALESCE(x.ModifiedAt, x.CreatedAt) END ASC,
                 CASE WHEN @SortBy = 'changed' AND @SortDesc = 1 THEN COALESCE(x.ModifiedAt, x.CreatedAt) END DESC,
                 x.Code
        OFFSET (@PageNumber - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY
        OPTION (RECOMPILE);
    ELSE IF @SortDesc = 1
        INSERT INTO #Page (Id, Code)
        SELECT x.LocationId, x.Code
        FROM Core.Location AS x WITH (INDEX (IX_Location_Tenant_Code))
        WHERE x.TenantId = @TenantId AND x.IsDeleted = 0 AND (@IncludeInactive = 1 OR x.IsActive = 1)
          AND (@Search IS NULL OR x.Code LIKE @Prefix OR x.Name LIKE @Prefix)
        ORDER BY x.Code DESC
        OFFSET (@PageNumber - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY
        OPTION (RECOMPILE);
    ELSE
        INSERT INTO #Page (Id, Code)
        SELECT x.LocationId, x.Code
        FROM Core.Location AS x WITH (INDEX (IX_Location_Tenant_Code))
        WHERE x.TenantId = @TenantId AND x.IsDeleted = 0 AND (@IncludeInactive = 1 OR x.IsActive = 1)
          AND (@Search IS NULL OR x.Code LIKE @Prefix OR x.Name LIKE @Prefix)
        ORDER BY x.Code
        OFFSET (@PageNumber - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY
        OPTION (RECOMPILE);

    SELECT x.Code, x.Name, p.Code AS ParentCode, p.Name AS ParentName, x.Depth, x.IsActive, x.LocationType, x.Address,
           CAST(CASE WHEN kid.One IS NULL THEN 0 ELSE 1 END AS BIT) AS HasChildren,
           COALESCE(mu.DisplayName, cu.DisplayName) AS ChangedBy,
           COALESCE(x.ModifiedAt, x.CreatedAt) AS ChangedAt
    FROM #Page AS pg
    INNER LOOP JOIN Core.Location AS x ON x.LocationId = pg.Id
    LEFT JOIN Core.Location AS p ON p.LocationId = x.ParentLocationId
    OUTER APPLY (SELECT TOP (1) 1 AS One FROM Core.Location AS c WITH (INDEX (IX_Location_Tenant_Parent))
                 WHERE c.TenantId = @TenantId AND c.ParentLocationId = x.LocationId AND c.IsDeleted = 0) AS kid
    LEFT JOIN Security.UserAccount AS mu ON mu.UserId = x.ModifiedBy
    LEFT JOIN Security.UserAccount AS cu ON cu.UserId = x.CreatedBy
    ORDER BY pg.RowNo
    OPTION (RECOMPILE, FORCE ORDER);  -- at most @PageSize rows: always seek per row, whatever the session settings

    SELECT COUNT_BIG(*) AS Total
    FROM Core.Location AS x
    WHERE x.TenantId = @TenantId AND x.IsDeleted = 0 AND (@IncludeInactive = 1 OR x.IsActive = 1)
      AND (@Search IS NULL OR x.Code LIKE @Prefix OR x.Name LIKE @Prefix)
    OPTION (RECOMPILE);
END;
GO
