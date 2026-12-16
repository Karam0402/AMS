/* Maintenance cost and downtime per asset for work orders completed between two dates. */
CREATE OR ALTER PROCEDURE Reporting.usp_MaintenanceCost
    @FromDate        DATE = NULL,
    @ToDate          DATE = NULL,
    @LocationCode    NVARCHAR(50) = NULL,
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
    SET @ToDate = ISNULL(@ToDate, CAST(SYSUTCDATETIME() AS DATE));
    SET @FromDate = ISNULL(@FromDate, DATEADD(MONTH, -3, @ToDate));
    SELECT TOP (@MaxRows) a.AssetTag, a.Name AS AssetName, c.Name AS Category, l.Name AS Location,
           COUNT(*) AS WorkOrders, SUM(CASE WHEN w.WorkType = 'Preventive' THEN 1 ELSE 0 END) AS Preventive,
           SUM(CASE WHEN w.WorkType = 'Corrective' THEN 1 ELSE 0 END) AS Corrective,
           SUM(ISNULL(w.LaborCost, 0)) AS LaborCost, SUM(ISNULL(w.PartsCost, 0)) AS PartsCost, SUM(ISNULL(w.OtherCost, 0)) AS OtherCost,
           SUM(ISNULL(w.LaborCost, 0) + ISNULL(w.PartsCost, 0) + ISNULL(w.OtherCost, 0)) AS TotalCost,
           SUM(ISNULL(w.DowntimeMinutes, 0)) AS DowntimeMinutes, a.PurchaseCost
    FROM Maintenance.WorkOrder w
    INNER JOIN Asset.Asset a ON a.AssetId = w.AssetId
    INNER JOIN Asset.Category c ON c.CategoryId = a.CategoryId
    LEFT JOIN Core.Location l ON l.LocationId = a.LocationId
    WHERE w.TenantId = @TenantId AND w.Status = 'Completed' AND CAST(w.CompletedAt AS DATE) BETWEEN @FromDate AND @ToDate
      AND (@LocationCode IS NULL OR a.LocationId IN (SELECT LocationId FROM Reporting.fn_LocationTree(@TenantId, @LocationCode)))
      AND (@CategoryCode IS NULL OR a.CategoryId IN (SELECT CategoryId FROM Reporting.fn_CategoryTree(@TenantId, @CategoryCode)))
    GROUP BY a.AssetTag, a.Name, c.Name, l.Name, a.PurchaseCost
    ORDER BY TotalCost DESC, a.AssetTag
    OPTION (RECOMPILE, MAXRECURSION 20);
END;
GO
