/*
  One dropdown list. Result 1: the list (no row if not found). Result 2: its items, in display order.
  Codes starting with SYS_ are master-data lists, read live from their master tables so every module and every
  Form Builder dropdown shares one source: SYS_LOCATIONS (Core.Location), SYS_DEPARTMENTS (Core.Department),
  SYS_ASSET_CATEGORIES (Core.Category), SYS_STATUSES (Core.Status), SYS_VENDORS (Core.Vendor), SYS_BRANDS (Core.Brand), SYS_MODELS (Core.Model), SYS_CONDITIONS (Core.Condition), SYS_LANGUAGES (Core.Language) and SYS_CURRENCIES (Core.Currency). They are read-only here; they are kept in their own master screens.
  Hint is the parent path, so two places with the same name can be told apart.

  Locations and departments can hold hundreds of thousands of rows, so they are ServerSearch lists: they return only
  the items named in @CodesJson (a JSON array of codes), or the first @Top matches of @Search (start of the code or
  name first, then the name containing the term), or with neither the first @Top top-level items. Small lists
  ignore @Search and @Top but honour @CodesJson.
*/
CREATE OR ALTER PROCEDURE Configuration.usp_LookupList_Get
    @ListCode       NVARCHAR(50),
    @Search         NVARCHAR(100) = NULL,
    @CodesJson      NVARCHAR(MAX) = NULL,
    @Top            INT = NULL,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @CodesJson IS NOT NULL AND ISJSON(@CodesJson) = 0
        THROW 50023, 'INVALID_CODES|The codes are not valid.', 1;

    SET @Search = NULLIF(LTRIM(RTRIM(@Search)), N'');
    IF @Top IS NULL OR @Top NOT BETWEEN 1 AND 200 SET @Top = 50;
    -- Escape LIKE wildcards so codes with _ or % match literally.
    DECLARE @Escaped NVARCHAR(210) = REPLACE(REPLACE(REPLACE(@Search, N'[', N'[[]'), N'_', N'[_]'), N'%', N'[%]');
    DECLARE @Prefix NVARCHAR(212) = @Escaped + N'%';
    DECLARE @Contains NVARCHAR(212) = N'%' + @Escaped + N'%';
    DECLARE @Have INT;
    CREATE TABLE #Hit (Id INT PRIMARY KEY, Code NVARCHAR(50), Name NVARCHAR(200), IsActive BIT, ParentId INT, Rnk INT);

    IF @ListCode = N'SYS_LOCATIONS'
    BEGIN
        SELECT N'SYS_LOCATIONS' AS Code, N'Locations' AS Name, CAST(1 AS BIT) AS IsActive, CAST(1 AS BIT) AS IsSystem, CAST(1 AS BIT) AS ServerSearch;

        -- Never the whole table: exact codes, or the first @Top matches of a search, or the top level.
        IF @CodesJson IS NOT NULL
            INSERT INTO #Hit SELECT x.LocationId, x.Code, x.Name, x.IsActive, x.ParentLocationId, 0
            FROM Core.Location AS x
            WHERE x.TenantId = @TenantId AND x.IsDeleted = 0 AND x.Code IN (SELECT TOP (500) j.value FROM OPENJSON(@CodesJson) AS j);
        ELSE IF @Search IS NOT NULL
        BEGIN
            INSERT INTO #Hit
            SELECT TOP (@Top) h.Id, h.Code, h.Name, h.IsActive, h.ParentId, MIN(h.Rnk)
            FROM (
                SELECT * FROM (SELECT TOP (@Top) LocationId AS Id, Code, Name, IsActive, ParentLocationId AS ParentId, CASE WHEN Code = @Search THEN 0 ELSE 1 END AS Rnk
                               FROM Core.Location WHERE TenantId = @TenantId AND IsDeleted = 0 AND IsActive = 1 AND Code LIKE @Prefix ORDER BY Code) AS byCode
                UNION ALL
                SELECT * FROM (SELECT TOP (@Top) LocationId, Code, Name, IsActive, ParentLocationId, 2 AS Rnk
                               FROM Core.Location WHERE TenantId = @TenantId AND IsDeleted = 0 AND IsActive = 1 AND Name LIKE @Prefix ORDER BY Name) AS byName
            ) AS h
            GROUP BY h.Id, h.Code, h.Name, h.IsActive, h.ParentId
            ORDER BY MIN(h.Rnk), CASE WHEN MIN(h.Rnk) <= 1 THEN h.Code END, h.Name
            OPTION (RECOMPILE);

            -- Not enough by the start of the code or name: look for the words anywhere in the name ("delhi" finds "New Delhi").
            SET @Have = (SELECT COUNT(*) FROM #Hit);
            IF @Have < @Top
                INSERT INTO #Hit
                SELECT TOP (@Top - @Have) LocationId, Code, Name, IsActive, ParentLocationId, 3
                FROM Core.Location
                WHERE TenantId = @TenantId AND IsDeleted = 0 AND IsActive = 1 AND Name LIKE @Contains
                  AND LocationId NOT IN (SELECT Id FROM #Hit)
                ORDER BY Name
                OPTION (RECOMPILE);
        END
        ELSE
            INSERT INTO #Hit SELECT TOP (@Top) LocationId, Code, Name, IsActive, ParentLocationId, 0
            FROM Core.Location WHERE TenantId = @TenantId AND IsDeleted = 0 AND ParentLocationId IS NULL
            ORDER BY Name;

        WITH Up AS (
            SELECT h.Id AS HitId, h.ParentId AS NextId, CAST(N'' AS NVARCHAR(MAX)) AS Path, 0 AS Lvl
            FROM #Hit AS h
            UNION ALL
            SELECT u.HitId, p.ParentLocationId, CAST(p.Name AS NVARCHAR(MAX)) + CASE WHEN u.Path = N'' THEN N'' ELSE N' / ' + u.Path END, u.Lvl + 1
            FROM Up AS u JOIN Core.Location AS p ON p.LocationId = u.NextId
            WHERE u.Lvl < 12
        )
        SELECT h.Code, h.Name AS Label, CAST(ROW_NUMBER() OVER (ORDER BY h.Rnk, CASE WHEN h.Rnk <= 1 THEN h.Code END, h.Name, h.Code) AS INT) AS SortOrder, h.IsActive,
               NULLIF((SELECT TOP (1) u.Path FROM Up AS u WHERE u.HitId = h.Id ORDER BY u.Lvl DESC), N'') AS Hint
        FROM #Hit AS h
        ORDER BY SortOrder
        OPTION (MAXRECURSION 13);
        RETURN;
    END;

    IF @ListCode = N'SYS_DEPARTMENTS'
    BEGIN
        SELECT N'SYS_DEPARTMENTS' AS Code, N'Departments' AS Name, CAST(1 AS BIT) AS IsActive, CAST(1 AS BIT) AS IsSystem, CAST(1 AS BIT) AS ServerSearch;

        -- Never the whole table: exact codes, or the first @Top matches of a search, or the top level.
        IF @CodesJson IS NOT NULL
            INSERT INTO #Hit SELECT x.DepartmentId, x.Code, x.Name, x.IsActive, x.ParentDepartmentId, 0
            FROM Core.Department AS x
            WHERE x.TenantId = @TenantId AND x.IsDeleted = 0 AND x.Code IN (SELECT TOP (500) j.value FROM OPENJSON(@CodesJson) AS j);
        ELSE IF @Search IS NOT NULL
        BEGIN
            INSERT INTO #Hit
            SELECT TOP (@Top) h.Id, h.Code, h.Name, h.IsActive, h.ParentId, MIN(h.Rnk)
            FROM (
                SELECT * FROM (SELECT TOP (@Top) DepartmentId AS Id, Code, Name, IsActive, ParentDepartmentId AS ParentId, CASE WHEN Code = @Search THEN 0 ELSE 1 END AS Rnk
                               FROM Core.Department WHERE TenantId = @TenantId AND IsDeleted = 0 AND IsActive = 1 AND Code LIKE @Prefix ORDER BY Code) AS byCode
                UNION ALL
                SELECT * FROM (SELECT TOP (@Top) DepartmentId, Code, Name, IsActive, ParentDepartmentId, 2 AS Rnk
                               FROM Core.Department WHERE TenantId = @TenantId AND IsDeleted = 0 AND IsActive = 1 AND Name LIKE @Prefix ORDER BY Name) AS byName
            ) AS h
            GROUP BY h.Id, h.Code, h.Name, h.IsActive, h.ParentId
            ORDER BY MIN(h.Rnk), CASE WHEN MIN(h.Rnk) <= 1 THEN h.Code END, h.Name
            OPTION (RECOMPILE);

            -- Not enough by the start of the code or name: look for the words anywhere in the name ("delhi" finds "New Delhi").
            SET @Have = (SELECT COUNT(*) FROM #Hit);
            IF @Have < @Top
                INSERT INTO #Hit
                SELECT TOP (@Top - @Have) DepartmentId, Code, Name, IsActive, ParentDepartmentId, 3
                FROM Core.Department
                WHERE TenantId = @TenantId AND IsDeleted = 0 AND IsActive = 1 AND Name LIKE @Contains
                  AND DepartmentId NOT IN (SELECT Id FROM #Hit)
                ORDER BY Name
                OPTION (RECOMPILE);
        END
        ELSE
            INSERT INTO #Hit SELECT TOP (@Top) DepartmentId, Code, Name, IsActive, ParentDepartmentId, 0
            FROM Core.Department WHERE TenantId = @TenantId AND IsDeleted = 0 AND ParentDepartmentId IS NULL
            ORDER BY Name;

        WITH Up AS (
            SELECT h.Id AS HitId, h.ParentId AS NextId, CAST(N'' AS NVARCHAR(MAX)) AS Path, 0 AS Lvl
            FROM #Hit AS h
            UNION ALL
            SELECT u.HitId, p.ParentDepartmentId, CAST(p.Name AS NVARCHAR(MAX)) + CASE WHEN u.Path = N'' THEN N'' ELSE N' / ' + u.Path END, u.Lvl + 1
            FROM Up AS u JOIN Core.Department AS p ON p.DepartmentId = u.NextId
            WHERE u.Lvl < 12
        )
        SELECT h.Code, h.Name AS Label, CAST(ROW_NUMBER() OVER (ORDER BY h.Rnk, CASE WHEN h.Rnk <= 1 THEN h.Code END, h.Name, h.Code) AS INT) AS SortOrder, h.IsActive,
               NULLIF((SELECT TOP (1) u.Path FROM Up AS u WHERE u.HitId = h.Id ORDER BY u.Lvl DESC), N'') AS Hint
        FROM #Hit AS h
        ORDER BY SortOrder
        OPTION (MAXRECURSION 13);
        RETURN;
    END;

    IF @ListCode = N'SYS_ASSET_CATEGORIES'
    BEGIN
        SELECT N'SYS_ASSET_CATEGORIES' AS Code, N'Asset categories' AS Name, CAST(1 AS BIT) AS IsActive, CAST(1 AS BIT) AS IsSystem, CAST(0 AS BIT) AS ServerSearch;

        WITH Tree AS (
            SELECT CategoryId, Code, Name, IsActive, CAST(N'' AS NVARCHAR(MAX)) AS Path, CAST(Name AS NVARCHAR(MAX)) AS SortKey
            FROM Core.Category WHERE TenantId = @TenantId AND ParentCategoryId IS NULL
            UNION ALL
            SELECT c.CategoryId, c.Code, c.Name, CAST(c.IsActive & t.IsActive AS BIT),
                   CASE WHEN t.Path = N'' THEN CAST(t.Name AS NVARCHAR(MAX)) ELSE t.Path + N' / ' + t.Name END,
                   t.SortKey + NCHAR(1) + c.Name
            FROM Core.Category AS c JOIN Tree AS t ON c.ParentCategoryId = t.CategoryId
            WHERE c.TenantId = @TenantId
        )
        SELECT Code, Name AS Label, CAST(ROW_NUMBER() OVER (ORDER BY SortKey, Code) AS INT) AS SortOrder, IsActive, NULLIF(Path, N'') AS Hint
        FROM Tree
        WHERE @CodesJson IS NULL OR Code IN (SELECT j.value FROM OPENJSON(@CodesJson) AS j)
        ORDER BY SortOrder
        OPTION (MAXRECURSION 32);
        RETURN;
    END;

    IF @ListCode = N'SYS_STATUSES'
    BEGIN
        SELECT N'SYS_STATUSES' AS Code, N'Statuses' AS Name, CAST(1 AS BIT) AS IsActive, CAST(1 AS BIT) AS IsSystem, CAST(0 AS BIT) AS ServerSearch;

        SELECT s.Code, s.Name AS Label, CAST(ROW_NUMBER() OVER (ORDER BY t.SortOrder, s.SortOrder, s.Name) AS INT) AS SortOrder, s.IsActive,
               t.Name + COALESCE(N' / ' + p.Name, N'') AS Hint
        FROM Core.Status AS s JOIN Core.StatusType AS t ON t.StatusTypeId = s.StatusTypeId
        LEFT JOIN Core.Status AS p ON p.StatusId = s.ParentStatusId
        WHERE s.TenantId = @TenantId
          AND (@CodesJson IS NULL OR s.Code IN (SELECT j.value FROM OPENJSON(@CodesJson) AS j))
        ORDER BY SortOrder;
        RETURN;
    END;

    IF @ListCode = N'SYS_VENDORS'
    BEGIN
        SELECT N'SYS_VENDORS' AS Code, N'Vendors' AS Name, CAST(1 AS BIT) AS IsActive, CAST(1 AS BIT) AS IsSystem, CAST(0 AS BIT) AS ServerSearch;

        SELECT v.Code, v.Name AS Label, CAST(ROW_NUMBER() OVER (ORDER BY v.Name, v.Code) AS INT) AS SortOrder, v.IsActive,
               v.City AS Hint
        FROM Core.Vendor AS v
        WHERE v.TenantId = @TenantId
          AND (@CodesJson IS NULL OR v.Code IN (SELECT j.value FROM OPENJSON(@CodesJson) AS j))
        ORDER BY SortOrder;
        RETURN;
    END;

    IF @ListCode = N'SYS_BRANDS'
    BEGIN
        SELECT N'SYS_BRANDS' AS Code, N'Brands' AS Name, CAST(1 AS BIT) AS IsActive, CAST(1 AS BIT) AS IsSystem, CAST(0 AS BIT) AS ServerSearch;

        SELECT b.Code, b.Name AS Label, CAST(ROW_NUMBER() OVER (ORDER BY b.Name, b.Code) AS INT) AS SortOrder, b.IsActive, CAST(NULL AS NVARCHAR(200)) AS Hint
        FROM Core.Brand AS b
        WHERE b.TenantId = @TenantId
          AND (@CodesJson IS NULL OR b.Code IN (SELECT j.value FROM OPENJSON(@CodesJson) AS j))
        ORDER BY SortOrder;
        RETURN;
    END;

    IF @ListCode = N'SYS_CONDITIONS'
    BEGIN
        EXEC Core.usp_Condition_EnsureDefaults @TenantId = @TenantId, @UserId = @UserId;
        SELECT N'SYS_CONDITIONS' AS Code, N'Conditions' AS Name, CAST(1 AS BIT) AS IsActive, CAST(1 AS BIT) AS IsSystem, CAST(0 AS BIT) AS ServerSearch;

        SELECT CAST(c.Code AS NVARCHAR(50)) AS Code, c.Name AS Label, CAST(ROW_NUMBER() OVER (ORDER BY c.SortOrder, c.Name, c.Code) AS INT) AS SortOrder, c.IsActive,
               CAST(NULL AS NVARCHAR(200)) AS Hint
        FROM Core.Condition AS c
        WHERE c.TenantId = @TenantId
          AND (@CodesJson IS NULL OR c.Code IN (SELECT j.value FROM OPENJSON(@CodesJson) AS j))
        ORDER BY SortOrder;
        RETURN;
    END;

    IF @ListCode = N'SYS_LANGUAGES'
    BEGIN
        -- The languages of the application (Core.Language, kept on Platform › Languages); shared by every organisation.
        SELECT N'SYS_LANGUAGES' AS Code, N'Languages' AS Name, CAST(1 AS BIT) AS IsActive, CAST(1 AS BIT) AS IsSystem, CAST(0 AS BIT) AS ServerSearch;

        SELECT CAST(l.LanguageCode AS NVARCHAR(50)) AS Code,
               CASE WHEN l.NativeName <> l.Name THEN l.Name + N' · ' + l.NativeName ELSE l.Name END AS Label,
               CAST(ROW_NUMBER() OVER (ORDER BY l.SortOrder, l.Name, l.LanguageCode) AS INT) AS SortOrder, l.IsActive,
               CAST(CASE WHEN l.IsRtl = 1 THEN N'Right to left' END AS NVARCHAR(200)) AS Hint
        FROM Core.Language AS l
        WHERE @CodesJson IS NULL OR l.LanguageCode IN (SELECT j.value FROM OPENJSON(@CodesJson) AS j)
        ORDER BY SortOrder;
        RETURN;
    END;

    IF @ListCode = N'SYS_CURRENCIES'
    BEGIN
        -- The currencies (Core.Currency, kept on Platform › Currencies); shared by every organisation. Hint is the symbol.
        SELECT N'SYS_CURRENCIES' AS Code, N'Currencies' AS Name, CAST(1 AS BIT) AS IsActive, CAST(1 AS BIT) AS IsSystem, CAST(0 AS BIT) AS ServerSearch;

        SELECT CAST(c.CurrencyCode AS NVARCHAR(50)) AS Code, CAST(c.CurrencyCode AS NVARCHAR(10)) + N' · ' + c.Name AS Label,
               CAST(ROW_NUMBER() OVER (ORDER BY c.SortOrder, c.CurrencyCode) AS INT) AS SortOrder, c.IsActive,
               CAST(c.Symbol AS NVARCHAR(200)) AS Hint
        FROM Core.Currency AS c
        WHERE @CodesJson IS NULL OR c.CurrencyCode IN (SELECT j.value FROM OPENJSON(@CodesJson) AS j)
        ORDER BY SortOrder;
        RETURN;
    END;

    IF @ListCode = N'SYS_MODELS'
    BEGIN
        SELECT N'SYS_MODELS' AS Code, N'Models' AS Name, CAST(1 AS BIT) AS IsActive, CAST(1 AS BIT) AS IsSystem, CAST(0 AS BIT) AS ServerSearch;

        SELECT m.Code, m.Name AS Label, CAST(ROW_NUMBER() OVER (ORDER BY m.Name, m.Code) AS INT) AS SortOrder, m.IsActive, br.Name AS Hint
        FROM Core.Model AS m LEFT JOIN Core.Brand AS br ON br.BrandId = m.BrandId
        WHERE m.TenantId = @TenantId
          AND (@CodesJson IS NULL OR m.Code IN (SELECT j.value FROM OPENJSON(@CodesJson) AS j))
        ORDER BY SortOrder;
        RETURN;
    END;

    DECLARE @ListId INT = (SELECT LookupListId FROM Configuration.LookupList WHERE TenantId = @TenantId AND Code = @ListCode);

    SELECT Code, Name, IsActive, CAST(0 AS BIT) AS IsSystem, CAST(0 AS BIT) AS ServerSearch FROM Configuration.LookupList WHERE LookupListId = @ListId;

    SELECT Code, Label, SortOrder, IsActive, CAST(NULL AS NVARCHAR(MAX)) AS Hint
    FROM Configuration.LookupItem
    WHERE LookupListId = @ListId
      AND (@CodesJson IS NULL OR Code IN (SELECT j.value FROM OPENJSON(@CodesJson) AS j))
    ORDER BY SortOrder, Label;
END;
GO
