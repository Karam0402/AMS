/* Asset counts and purchase value grouped by category, location, department or status. Disposed assets are excluded. */
CREATE OR ALTER PROCEDURE Reporting.usp_AssetSummary
    @GroupBy         VARCHAR(12) = 'Category',
    @LocationCode    NVARCHAR(50) = NULL,
    @DepartmentCode  NVARCHAR(50) = NULL,
    @CategoryCode    NVARCHAR(50) = NULL,
    @MaxRows         INT = NULL,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    SET @MaxRows = CASE WHEN @MaxRows IS NULL OR @MaxRows < 1 OR @MaxRows > 100000 THEN 100000 ELSE @MaxRows END;
    IF @GroupBy NOT IN ('Category', 'Location', 'Department', 'Status')
        THROW 50801, 'INVALID_GROUP|Group by Category, Location, Department or Status.', 1;
    SELECT TOP (@MaxRows) g.GroupName AS [Group], COUNT(*) AS Assets,
           SUM(CASE WHEN a.Status = 'Allocated' THEN 1 ELSE 0 END) AS Allocated,
           SUM(CASE WHEN a.Status = 'InStore' THEN 1 ELSE 0 END) AS InStore,
           SUM(CASE WHEN a.Status = 'InRepair' THEN 1 ELSE 0 END) AS InRepair,
           SUM(CASE WHEN a.Status = 'Lost' THEN 1 ELSE 0 END) AS Lost,
           SUM(CASE WHEN a.Status = 'Retired' THEN 1 ELSE 0 END) AS Retired,
           SUM(ISNULL(a.PurchaseCost, 0)) AS PurchaseValue
    FROM Asset.Asset a
    INNER JOIN Asset.Category c ON c.CategoryId = a.CategoryId
    LEFT JOIN Core.Location l ON l.LocationId = a.LocationId
    LEFT JOIN Core.Department d ON d.DepartmentId = a.DepartmentId
    CROSS APPLY (SELECT CASE @GroupBy WHEN 'Category' THEN c.Name WHEN 'Location' THEN ISNULL(l.Name, N'(no location)')
                                      WHEN 'Department' THEN ISNULL(d.Name, N'(no department)') ELSE a.Status END AS GroupName) g
    WHERE a.TenantId = @TenantId AND a.IsDeleted = 0 AND a.Status <> 'Disposed'
      AND (@LocationCode IS NULL OR a.LocationId IN (SELECT LocationId FROM Reporting.fn_LocationTree(@TenantId, @LocationCode)))
      AND (@DepartmentCode IS NULL OR a.DepartmentId IN (SELECT DepartmentId FROM Reporting.fn_DepartmentTree(@TenantId, @DepartmentCode)))
      AND (@CategoryCode IS NULL OR a.CategoryId IN (SELECT CategoryId FROM Reporting.fn_CategoryTree(@TenantId, @CategoryCode)))
    GROUP BY g.GroupName
    ORDER BY COUNT(*) DESC, g.GroupName
    OPTION (RECOMPILE, MAXRECURSION 20);
END;
GO
