/*
  The location master as a flat, paged table (Code order), for the table view. @Search: code or name starting with it.
  Each row carries its parent, and who last changed it and when. Result 1: rows. Result 2: total.
*/
CREATE OR ALTER PROCEDURE Core.usp_Location_Table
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

    -- Page on ids first (code order), then fetch details only for the page.
    SELECT x.LocationId AS Id, x.Code
    INTO #Page
    FROM Core.Location AS x
    WHERE x.TenantId = @TenantId AND x.IsDeleted = 0 AND (@IncludeInactive = 1 OR x.IsActive = 1)
      AND (@Search IS NULL OR x.Code LIKE @Prefix OR x.Name LIKE @Prefix)
    ORDER BY x.Code
    OFFSET (@PageNumber - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY
    OPTION (RECOMPILE);

    SELECT x.Code, x.Name, p.Code AS ParentCode, p.Name AS ParentName, x.Depth, x.IsActive, x.LocationType, x.Address,
           CAST(CASE WHEN EXISTS (SELECT 1 FROM Core.Location AS c WHERE c.TenantId = @TenantId AND c.ParentLocationId = x.LocationId AND c.IsDeleted = 0) THEN 1 ELSE 0 END AS BIT) AS HasChildren,
           COALESCE(mu.DisplayName, mu.UserName, cu.DisplayName, cu.UserName) AS ChangedBy,
           COALESCE(x.ModifiedAt, x.CreatedAt) AS ChangedAt
    FROM #Page AS pg
    JOIN Core.Location AS x ON x.LocationId = pg.Id
    LEFT JOIN Core.Location AS p ON p.LocationId = x.ParentLocationId
    LEFT JOIN Security.UserAccount AS mu ON mu.UserId = x.ModifiedBy
    LEFT JOIN Security.UserAccount AS cu ON cu.UserId = x.CreatedBy
    ORDER BY pg.Code;

    SELECT COUNT_BIG(*) AS Total
    FROM Core.Location AS x
    WHERE x.TenantId = @TenantId AND x.IsDeleted = 0 AND (@IncludeInactive = 1 OR x.IsActive = 1)
      AND (@Search IS NULL OR x.Code LIKE @Prefix OR x.Name LIKE @Prefix)
    OPTION (RECOMPILE);
END;
GO
