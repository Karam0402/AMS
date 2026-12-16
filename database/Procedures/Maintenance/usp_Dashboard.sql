/*
  Maintenance figures: work orders by status, overdue, due in the next 7 days, completed and cost this month,
  preventive compliance (completed on or before the due date) over the last 90 days, and cost by month for 12 months.
*/
CREATE OR ALTER PROCEDURE Maintenance.usp_Dashboard
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    DECLARE @Today DATE = CAST(@Now AS DATE);
    DECLARE @MonthStart DATE = DATEFROMPARTS(YEAR(@Today), MONTH(@Today), 1);

    SELECT
        SUM(CASE WHEN Status = 'Open' THEN 1 ELSE 0 END) AS OpenCount,
        SUM(CASE WHEN Status = 'InProgress' THEN 1 ELSE 0 END) AS InProgressCount,
        SUM(CASE WHEN Status = 'OnHold' THEN 1 ELSE 0 END) AS OnHoldCount,
        SUM(CASE WHEN Status IN ('Open', 'InProgress', 'OnHold') AND DueDate < @Today THEN 1 ELSE 0 END) AS OverdueCount,
        SUM(CASE WHEN Status IN ('Open', 'InProgress', 'OnHold') AND DueDate BETWEEN @Today AND DATEADD(DAY, 7, @Today) THEN 1 ELSE 0 END) AS DueSoonCount,
        SUM(CASE WHEN Status = 'Completed' AND CompletedAt >= @MonthStart THEN 1 ELSE 0 END) AS CompletedThisMonth,
        SUM(CASE WHEN Status = 'Completed' AND CompletedAt >= @MonthStart THEN ISNULL(LaborCost, 0) + ISNULL(PartsCost, 0) + ISNULL(OtherCost, 0) ELSE 0 END) AS CostThisMonth,
        SUM(CASE WHEN Status = 'Completed' AND CompletedAt >= @MonthStart THEN ISNULL(DowntimeMinutes, 0) ELSE 0 END) AS DowntimeMinutesThisMonth,
        (SELECT COUNT(*) FROM Maintenance.[Plan] WHERE TenantId = @TenantId AND IsActive = 1) AS ActivePlans,
        CAST(100.0 * SUM(CASE WHEN WorkType = 'Preventive' AND Status = 'Completed' AND CompletedAt >= DATEADD(DAY, -90, @Now) AND CAST(CompletedAt AS DATE) <= DueDate THEN 1 ELSE 0 END)
             / NULLIF(SUM(CASE WHEN WorkType = 'Preventive' AND Status = 'Completed' AND CompletedAt >= DATEADD(DAY, -90, @Now) THEN 1 ELSE 0 END), 0) AS DECIMAL(5,1)) AS PreventiveCompliancePercent
    FROM Maintenance.WorkOrder
    WHERE TenantId = @TenantId;

    SELECT CONVERT(CHAR(7), CompletedAt, 126) AS Month, COUNT(*) AS Completed,
           SUM(ISNULL(LaborCost, 0) + ISNULL(PartsCost, 0) + ISNULL(OtherCost, 0)) AS Cost,
           SUM(CASE WHEN WorkType = 'Preventive' THEN 1 ELSE 0 END) AS Preventive,
           SUM(CASE WHEN WorkType = 'Corrective' THEN 1 ELSE 0 END) AS Corrective
    FROM Maintenance.WorkOrder
    WHERE TenantId = @TenantId AND Status = 'Completed' AND CompletedAt >= DATEADD(MONTH, -11, @MonthStart)
    GROUP BY CONVERT(CHAR(7), CompletedAt, 126)
    ORDER BY Month;

    SELECT TOP (5) a.AssetTag, a.Name AS AssetName, COUNT(*) AS WorkOrders, SUM(ISNULL(w.LaborCost, 0) + ISNULL(w.PartsCost, 0) + ISNULL(w.OtherCost, 0)) AS Cost,
           SUM(ISNULL(w.DowntimeMinutes, 0)) AS DowntimeMinutes
    FROM Maintenance.WorkOrder w
    INNER JOIN Asset.vw_AssetRef a ON a.AssetId = w.AssetId AND a.TenantId = @TenantId
    WHERE w.TenantId = @TenantId AND w.Status = 'Completed' AND w.CompletedAt >= DATEADD(MONTH, -11, @MonthStart)
    GROUP BY a.AssetTag, a.Name
    ORDER BY Cost DESC, WorkOrders DESC;
END;
GO
