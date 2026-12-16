/*
  One dropdown list. Result 1: the list (no row if not found). Result 2: its items, in display order.
  Codes starting with SYS_ are master-data lists, read live from their master tables so every module and every
  Form Builder dropdown shares one source: SYS_LOCATIONS (Core.Location), SYS_DEPARTMENTS (Core.Department)
  and SYS_ASSET_CATEGORIES (Asset.Category). They are read-only here; they are kept in their own master screens.
  Hint is the parent path (tree masters), so two places with the same name can be told apart.
*/
CREATE OR ALTER PROCEDURE Configuration.usp_LookupList_Get
    @ListCode       NVARCHAR(50),
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    IF @ListCode = N'SYS_LOCATIONS'
    BEGIN
        SELECT N'SYS_LOCATIONS' AS Code, N'Locations' AS Name, CAST(1 AS BIT) AS IsActive, CAST(1 AS BIT) AS IsSystem;

        WITH Tree AS (
            SELECT LocationId, Code, Name, IsActive, CAST(N'' AS NVARCHAR(MAX)) AS Path, CAST(Name AS NVARCHAR(MAX)) AS SortKey
            FROM Core.Location WHERE TenantId = @TenantId AND IsDeleted = 0 AND ParentLocationId IS NULL
            UNION ALL
            SELECT c.LocationId, c.Code, c.Name, CAST(c.IsActive & t.IsActive AS BIT),
                   CASE WHEN t.Path = N'' THEN CAST(t.Name AS NVARCHAR(MAX)) ELSE t.Path + N' / ' + t.Name END,
                   t.SortKey + NCHAR(1) + c.Name
            FROM Core.Location AS c JOIN Tree AS t ON c.ParentLocationId = t.LocationId
            WHERE c.TenantId = @TenantId AND c.IsDeleted = 0
        )
        SELECT Code, Name AS Label, CAST(ROW_NUMBER() OVER (ORDER BY SortKey, Code) AS INT) AS SortOrder, IsActive, NULLIF(Path, N'') AS Hint
        FROM Tree
        ORDER BY SortOrder
        OPTION (MAXRECURSION 32);
        RETURN;
    END;

    IF @ListCode = N'SYS_DEPARTMENTS'
    BEGIN
        SELECT N'SYS_DEPARTMENTS' AS Code, N'Departments' AS Name, CAST(1 AS BIT) AS IsActive, CAST(1 AS BIT) AS IsSystem;

        WITH Tree AS (
            SELECT DepartmentId, Code, Name, IsActive, CAST(N'' AS NVARCHAR(MAX)) AS Path, CAST(Name AS NVARCHAR(MAX)) AS SortKey
            FROM Core.Department WHERE TenantId = @TenantId AND IsDeleted = 0 AND ParentDepartmentId IS NULL
            UNION ALL
            SELECT c.DepartmentId, c.Code, c.Name, CAST(c.IsActive & t.IsActive AS BIT),
                   CASE WHEN t.Path = N'' THEN CAST(t.Name AS NVARCHAR(MAX)) ELSE t.Path + N' / ' + t.Name END,
                   t.SortKey + NCHAR(1) + c.Name
            FROM Core.Department AS c JOIN Tree AS t ON c.ParentDepartmentId = t.DepartmentId
            WHERE c.TenantId = @TenantId AND c.IsDeleted = 0
        )
        SELECT Code, Name AS Label, CAST(ROW_NUMBER() OVER (ORDER BY SortKey, Code) AS INT) AS SortOrder, IsActive, NULLIF(Path, N'') AS Hint
        FROM Tree
        ORDER BY SortOrder
        OPTION (MAXRECURSION 32);
        RETURN;
    END;

    IF @ListCode = N'SYS_ASSET_CATEGORIES'
    BEGIN
        SELECT N'SYS_ASSET_CATEGORIES' AS Code, N'Asset categories' AS Name, CAST(1 AS BIT) AS IsActive, CAST(1 AS BIT) AS IsSystem;

        WITH Tree AS (
            SELECT CategoryId, Code, Name, IsActive, CAST(N'' AS NVARCHAR(MAX)) AS Path, CAST(Name AS NVARCHAR(MAX)) AS SortKey
            FROM Asset.Category WHERE TenantId = @TenantId AND ParentCategoryId IS NULL
            UNION ALL
            SELECT c.CategoryId, c.Code, c.Name, CAST(c.IsActive & t.IsActive AS BIT),
                   CASE WHEN t.Path = N'' THEN CAST(t.Name AS NVARCHAR(MAX)) ELSE t.Path + N' / ' + t.Name END,
                   t.SortKey + NCHAR(1) + c.Name
            FROM Asset.Category AS c JOIN Tree AS t ON c.ParentCategoryId = t.CategoryId
            WHERE c.TenantId = @TenantId
        )
        SELECT Code, Name AS Label, CAST(ROW_NUMBER() OVER (ORDER BY SortKey, Code) AS INT) AS SortOrder, IsActive, NULLIF(Path, N'') AS Hint
        FROM Tree
        ORDER BY SortOrder
        OPTION (MAXRECURSION 32);
        RETURN;
    END;

    DECLARE @ListId INT = (SELECT LookupListId FROM Configuration.LookupList WHERE TenantId = @TenantId AND Code = @ListCode);

    SELECT Code, Name, IsActive, CAST(0 AS BIT) AS IsSystem FROM Configuration.LookupList WHERE LookupListId = @ListId;

    SELECT Code, Label, SortOrder, IsActive, CAST(NULL AS NVARCHAR(MAX)) AS Hint
    FROM Configuration.LookupItem
    WHERE LookupListId = @ListId
    ORDER BY SortOrder, Label;
END;
GO
