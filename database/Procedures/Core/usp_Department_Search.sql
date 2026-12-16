/*
  Finds departments whose code or name starts with @Search (an exact code match comes first), at most @Top rows,
  each with its path from the top of the tree, so the screen can open the tree at that point.
*/
CREATE OR ALTER PROCEDURE Core.usp_Department_Search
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
        THROW 50406, 'SEARCH_REQUIRED|Type part of a code or name to search.', 1;
    IF @Top NOT BETWEEN 1 AND 200 SET @Top = 50;
    -- Escape LIKE wildcards so codes with _ or % match literally.
    DECLARE @Prefix NVARCHAR(210) = REPLACE(REPLACE(REPLACE(@Search, N'[', N'[[]'), N'_', N'[_]'), N'%', N'[%]') + N'%';

    -- Each branch stops after @Top rows using its own index, so a common prefix never scans the whole table.
    SELECT TOP (@Top) x.DepartmentId, x.Code, x.Name, x.Depth, x.IsActive, x.ParentDepartmentId,
           CASE WHEN x.Code = @Search THEN 0 WHEN x.Code LIKE @Prefix THEN 1 ELSE 2 END AS Rank
    INTO #Hit
    FROM (
        SELECT * FROM (
            SELECT TOP (@Top) DepartmentId, Code, Name, Depth, IsActive, ParentDepartmentId FROM Core.Department
            WHERE TenantId = @TenantId AND IsDeleted = 0 AND Code LIKE @Prefix AND (@IncludeInactive = 1 OR IsActive = 1)
            ORDER BY Code
        ) AS byCode
        UNION
        SELECT * FROM (
            SELECT TOP (@Top) DepartmentId, Code, Name, Depth, IsActive, ParentDepartmentId FROM Core.Department
            WHERE TenantId = @TenantId AND IsDeleted = 0 AND Name LIKE @Prefix AND (@IncludeInactive = 1 OR IsActive = 1)
            ORDER BY Name, DepartmentId
        ) AS byName
    ) AS x
    ORDER BY CASE WHEN x.Code = @Search THEN 0 WHEN x.Code LIKE @Prefix THEN 1 ELSE 2 END, x.Name, x.Code
    OPTION (RECOMPILE);

    WITH Up AS (
        SELECT h.DepartmentId AS HitId, h.ParentDepartmentId AS NextId, CAST(N'' AS NVARCHAR(MAX)) AS Path, 0 AS Lvl
        FROM #Hit AS h
        UNION ALL
        SELECT u.HitId, p.ParentDepartmentId, CAST(p.Code AS NVARCHAR(MAX)) + CASE WHEN u.Path = N'' THEN N'' ELSE N'/' + u.Path END, u.Lvl + 1
        FROM Up AS u JOIN Core.Department AS p ON p.DepartmentId = u.NextId
        WHERE u.Lvl < 10
    )
    SELECT h.Code, h.Name, h.Depth, h.IsActive,
           (SELECT TOP (1) u.Path FROM Up AS u WHERE u.HitId = h.DepartmentId ORDER BY u.Lvl DESC) AS ParentPath
    FROM #Hit AS h
    ORDER BY h.Rank, h.Name, h.Code
    OPTION (MAXRECURSION 11);
END;
GO
