/*
  One level of the location tree, paged: the children of @ParentCode, or the top level when it is null.
  Result 1: rows with HasChildren. Result 2: total count at this level.
*/
CREATE OR ALTER PROCEDURE Core.usp_Location_Children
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
        SET @ParentId = (SELECT LocationId FROM Core.Location WHERE TenantId = @TenantId AND Code = @ParentCode AND IsDeleted = 0);
        IF @ParentId IS NULL
            THROW 51301, 'LOCATION_NOT_FOUND|The location was not found.', 1;
    END;

    -- Page on the narrow index first, then look up children only for the rows on the page.
    WITH Page AS (
        SELECT x.LocationId, x.Name
        FROM Core.Location AS x
        WHERE x.TenantId = @TenantId AND x.IsDeleted = 0
          AND ((@ParentId IS NULL AND x.ParentLocationId IS NULL) OR x.ParentLocationId = @ParentId)
          AND (@IncludeInactive = 1 OR x.IsActive = 1)
        ORDER BY x.Name, x.LocationId  -- the index order, so no sort of the whole level
        OFFSET (@PageNumber - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY
    )
    SELECT x.Code, x.Name, x.Depth, x.IsActive, x.LocationType, x.Address,
           CAST(CASE WHEN EXISTS (SELECT 1 FROM Core.Location AS c WHERE c.TenantId = @TenantId AND c.ParentLocationId = x.LocationId AND c.IsDeleted = 0
                                  AND (@IncludeInactive = 1 OR c.IsActive = 1)) THEN 1 ELSE 0 END AS BIT) AS HasChildren
    FROM Page AS pg
    JOIN Core.Location AS x ON x.LocationId = pg.LocationId
    ORDER BY pg.Name, pg.LocationId
    OPTION (RECOMPILE);  -- folds the null-parent test so the (TenantId, Parent, Name) index is used

    SELECT COUNT_BIG(*) AS Total
    FROM Core.Location AS x
    WHERE x.TenantId = @TenantId AND x.IsDeleted = 0
      AND ((@ParentId IS NULL AND x.ParentLocationId IS NULL) OR x.ParentLocationId = @ParentId)
      AND (@IncludeInactive = 1 OR x.IsActive = 1)
    OPTION (RECOMPILE);
END;
GO
