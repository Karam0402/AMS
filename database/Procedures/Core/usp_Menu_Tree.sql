/*
  The signed-in user's menu. Walks Core.Menu from the top and keeps an option only when it is active, the user holds
  any of its permissions (Core.MenuPermission; none = everyone) and so do all its parents. ProductEnabled says whether
  the option, or one of its parents, belongs to a product the organisation has today (Core.ProductMenu, Core.TenantProduct).
  The API keeps a page only when ProductEnabled, and a section or group only when something below it is kept.
*/
CREATE OR ALTER PROCEDURE Core.usp_Menu_Tree
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    CREATE TABLE #Perm (Code NVARCHAR(150) PRIMARY KEY);
    INSERT INTO #Perm (Code)
    EXEC Security.usp_User_GetPermissions @TargetUserId = @UserId, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;

    DECLARE @Today DATE = CAST(SYSUTCDATETIME() AS DATE);
    CREATE TABLE #Enabled (MenuId INT PRIMARY KEY);
    INSERT INTO #Enabled (MenuId)
    SELECT DISTINCT pm.MenuId
    FROM Core.TenantProduct tp
    JOIN Core.Product p ON p.ProductId = tp.ProductId AND p.IsActive = 1
    JOIN Core.ProductMenu pm ON pm.ProductId = p.ProductId
    WHERE tp.TenantId = @TenantId
      AND (tp.ValidFrom IS NULL OR tp.ValidFrom <= @Today)
      AND (tp.ValidTo IS NULL OR tp.ValidTo >= @Today);

    -- The options the user may see, each with whether one of the organisation's products maps it directly.
    CREATE TABLE #Allowed (MenuId INT PRIMARY KEY, ParentMenuId INT NULL, Mapped BIT NOT NULL);
    INSERT INTO #Allowed (MenuId, ParentMenuId, Mapped)
    SELECT m.MenuId, m.ParentMenuId, CASE WHEN EXISTS (SELECT 1 FROM #Enabled e WHERE e.MenuId = m.MenuId) THEN 1 ELSE 0 END
    FROM Core.Menu m
    WHERE m.IsActive = 1
      AND (NOT EXISTS (SELECT 1 FROM Core.MenuPermission mp WHERE mp.MenuId = m.MenuId)
           OR EXISTS (SELECT 1 FROM Core.MenuPermission mp JOIN #Perm x ON x.Code = mp.PermissionCode WHERE mp.MenuId = m.MenuId));

    WITH Walk AS (
        SELECT a.MenuId, a.ParentMenuId, a.Mapped AS ProductEnabled, 0 AS Lvl
        FROM #Allowed a
        WHERE a.ParentMenuId IS NULL
        UNION ALL
        SELECT a.MenuId, a.ParentMenuId, CAST(CASE WHEN w.ProductEnabled = 1 OR a.Mapped = 1 THEN 1 ELSE 0 END AS BIT), w.Lvl + 1
        FROM Walk w
        JOIN #Allowed a ON a.ParentMenuId = w.MenuId
        WHERE w.Lvl < 10
    )
    SELECT m.Code, p.Code AS ParentCode, m.Label, m.Route, m.Icon, m.SortOrder, m.ExactMatch, w.ProductEnabled
    FROM Walk w
    JOIN Core.Menu m ON m.MenuId = w.MenuId
    LEFT JOIN Core.Menu p ON p.MenuId = w.ParentMenuId
    ORDER BY w.Lvl, m.SortOrder, m.Label
    OPTION (MAXRECURSION 11);
END;
GO
