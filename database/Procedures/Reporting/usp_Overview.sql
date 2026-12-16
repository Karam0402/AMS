/*
  The home dashboard across modules: headline numbers, assets by status and by top category, and 12 months of
  assets added, maintenance cost and tickets raised and resolved.
*/
CREATE OR ALTER PROCEDURE Reporting.usp_Overview
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME(), @Today DATE = CAST(SYSUTCDATETIME() AS DATE);
    DECLARE @MonthStart DATE = DATEFROMPARTS(YEAR(@Today), MONTH(@Today), 1);
    DECLARE @From DATE = DATEADD(MONTH, -11, @MonthStart);

    SELECT
        SUM(CASE WHEN Status <> 'Disposed' THEN 1 ELSE 0 END) AS TotalAssets,
        SUM(CASE WHEN Status = 'Allocated' THEN 1 ELSE 0 END) AS Allocated,
        SUM(CASE WHEN Status = 'InStore' THEN 1 ELSE 0 END) AS InStore,
        SUM(CASE WHEN Status = 'InRepair' THEN 1 ELSE 0 END) AS InRepair,
        SUM(CASE WHEN Status = 'Lost' THEN 1 ELSE 0 END) AS Lost,
        SUM(CASE WHEN Status <> 'Disposed' THEN ISNULL(PurchaseCost, 0) ELSE 0 END) AS AssetValue,
        SUM(CASE WHEN Status <> 'Disposed' AND WarrantyExpiry BETWEEN @Today AND DATEADD(DAY, 30, @Today) THEN 1 ELSE 0 END) AS WarrantyExpiring30,
        SUM(CASE WHEN CreatedAt >= DATEADD(DAY, -30, @Now) THEN 1 ELSE 0 END) AS NewAssets30,
        (SELECT COUNT(*) FROM Maintenance.WorkOrder WHERE TenantId = @TenantId AND Status IN ('Open', 'InProgress', 'OnHold')) AS OpenWorkOrders,
        (SELECT COUNT(*) FROM Maintenance.WorkOrder WHERE TenantId = @TenantId AND Status IN ('Open', 'InProgress', 'OnHold') AND DueDate < @Today) AS OverdueWorkOrders,
        (SELECT ISNULL(SUM(ISNULL(LaborCost, 0) + ISNULL(PartsCost, 0) + ISNULL(OtherCost, 0)), 0) FROM Maintenance.WorkOrder
            WHERE TenantId = @TenantId AND Status = 'Completed' AND CompletedAt >= @MonthStart) AS MaintenanceCostThisMonth,
        (SELECT COUNT(*) FROM Ticket.Ticket WHERE TenantId = @TenantId AND Status NOT IN ('Resolved', 'Closed')) AS OpenTickets,
        (SELECT COUNT(*) FROM Ticket.Ticket WHERE TenantId = @TenantId AND Status NOT IN ('Resolved', 'Closed')
            AND (ISNULL(FirstRespondedAt, @Now) > ResponseDueAt OR (CASE WHEN Status = 'OnHold' THEN OnHoldSince ELSE @Now END) > ResolutionDueAt)) AS BreachedTickets,
        (SELECT COUNT(*) FROM AssetAudit.Campaign WHERE TenantId = @TenantId AND Status IN ('InProgress', 'Verified', 'DiscrepancyFound', 'UnderReview')) AS ActiveAudits,
        (SELECT CAST(ROUND(100.0 * SUM(CASE WHEN i.Result = 'Found' AND i.HasDiscrepancy = 0 THEN 1 ELSE 0 END) / NULLIF(COUNT(*), 0), 1) AS DECIMAL(5,1))
            FROM AssetAudit.AuditItem i INNER JOIN AssetAudit.Campaign c ON c.CampaignId = i.CampaignId
            WHERE c.TenantId = @TenantId AND c.Status IN ('Approved', 'Closed') AND c.ApprovedAt >= DATEADD(MONTH, -12, @Now) AND i.InScope = 1) AS AuditAccuracyPercent
    FROM Asset.Asset WHERE TenantId = @TenantId AND IsDeleted = 0;

    SELECT Status, COUNT(*) AS Assets FROM Asset.Asset WHERE TenantId = @TenantId AND IsDeleted = 0 AND Status <> 'Disposed'
    GROUP BY Status ORDER BY COUNT(*) DESC;

    SELECT TOP (8) c.Name AS Category, COUNT(*) AS Assets, SUM(ISNULL(a.PurchaseCost, 0)) AS Value
    FROM Asset.Asset a INNER JOIN Asset.Category c ON c.CategoryId = a.CategoryId
    WHERE a.TenantId = @TenantId AND a.IsDeleted = 0 AND a.Status <> 'Disposed'
    GROUP BY c.Name ORDER BY COUNT(*) DESC, c.Name;

    WITH m AS (SELECT 0 AS N UNION ALL SELECT N + 1 FROM m WHERE N < 11)
    SELECT CONVERT(CHAR(7), DATEADD(MONTH, m.N, @From), 120) AS Month,
           (SELECT COUNT(*) FROM Asset.Asset a WHERE a.TenantId = @TenantId AND a.IsDeleted = 0
                AND a.CreatedAt >= DATEADD(MONTH, m.N, @From) AND a.CreatedAt < DATEADD(MONTH, m.N + 1, @From)) AS AssetsAdded,
           (SELECT ISNULL(SUM(ISNULL(w.LaborCost, 0) + ISNULL(w.PartsCost, 0) + ISNULL(w.OtherCost, 0)), 0) FROM Maintenance.WorkOrder w
                WHERE w.TenantId = @TenantId AND w.Status = 'Completed' AND w.CompletedAt >= DATEADD(MONTH, m.N, @From) AND w.CompletedAt < DATEADD(MONTH, m.N + 1, @From)) AS MaintenanceCost,
           (SELECT COUNT(*) FROM Ticket.Ticket t WHERE t.TenantId = @TenantId AND t.CreatedAt >= DATEADD(MONTH, m.N, @From) AND t.CreatedAt < DATEADD(MONTH, m.N + 1, @From)) AS TicketsRaised,
           (SELECT COUNT(*) FROM Ticket.Ticket t WHERE t.TenantId = @TenantId AND t.ResolvedAt >= DATEADD(MONTH, m.N, @From) AND t.ResolvedAt < DATEADD(MONTH, m.N + 1, @From)) AS TicketsResolved
    FROM m ORDER BY m.N;
END;
GO
