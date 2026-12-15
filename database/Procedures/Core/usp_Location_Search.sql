/*
  Finds locations whose code or name starts with @Search (an exact code match comes first), at most @Top rows,
  each with its path from the top of the tree, so the screen can open the tree at that point.
*/
CREATE OR ALTER PROCEDURE Core.usp_Location_Search
    @Search          NVARCHAR(100),
    @IncludeInactive BIT = 0,
    @Top             INT = 50,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    SET @Search = LTRIM(RTRIM(@Search));
    IF @Search IS NULL OR LEN(@Search) = 0
        THROW 50306, 'SEARCH_REQUIRED|Type part of a code or name to search.', 1;
    IF @Top NOT BETWEEN 1 AND 200 SET @Top = 50;
    -- Escape LIKE wildcards so codes with _ or % match literally.
    DECLARE @Prefix NVARCHAR(210) = REPLACE(REPLACE(REPLACE(@Search, N'[', N'[[]'), N'_', N'[_]'), N'%', N'[%]') + N'%';

    -- Each branch stops after @Top rows using its own index, so a common prefix never scans the whole table.
    SELECT TOP (@Top) x.LocationId, x.Code, x.Name, x.Depth, x.IsActive, x.LocationType, x.Address, x.ParentLocationId,
           CASE WHEN x.Code = @Search THEN 0 WHEN x.Code LIKE @Prefix THEN 1 ELSE 2 END AS Rank
    INTO #Hit
    FROM (
        SELECT * FROM (
            SELECT TOP (@Top) LocationId, Code, Name, Depth, IsActive, LocationType, Address, ParentLocationId FROM Core.Location
            WHERE TenantId = @TenantId AND IsDeleted = 0 AND Code LIKE @Prefix AND (@IncludeInactive = 1 OR IsActive = 1)
            ORDER BY Code
        ) AS byCode
        UNION
        SELECT * FROM (
            SELECT TOP (@Top) LocationId, Code, Name, Depth, IsActive, LocationType, Address, ParentLocationId FROM Core.Location
            WHERE TenantId = @TenantId AND IsDeleted = 0 AND Name LIKE @Prefix AND (@IncludeInactive = 1 OR IsActive = 1)
            ORDER BY Name, LocationId
        ) AS byName
    ) AS x
    ORDER BY CASE WHEN x.Code = @Search THEN 0 WHEN x.Code LIKE @Prefix THEN 1 ELSE 2 END, x.Name, x.Code
    OPTION (RECOMPILE);

    WITH Up AS (
        SELECT h.LocationId AS HitId, h.ParentLocationId AS NextId, CAST(N'' AS NVARCHAR(MAX)) AS Path, 0 AS Lvl
        FROM #Hit AS h
        UNION ALL
        SELECT u.HitId, p.ParentLocationId, CAST(p.Code AS NVARCHAR(MAX)) + CASE WHEN u.Path = N'' THEN N'' ELSE N'/' + u.Path END, u.Lvl + 1
        FROM Up AS u JOIN Core.Location AS p ON p.LocationId = u.NextId
        WHERE u.Lvl < 10
    )
    SELECT h.Code, h.Name, h.Depth, h.IsActive, h.LocationType, h.Address,
           (SELECT TOP (1) u.Path FROM Up AS u WHERE u.HitId = h.LocationId ORDER BY u.Lvl DESC) AS ParentPath
    FROM #Hit AS h
    ORDER BY h.Rank, h.Name, h.Code
    OPTION (MAXRECURSION 11);
END;
GO
