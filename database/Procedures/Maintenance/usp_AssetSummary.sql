/* Maintenance and ticket figures for one asset: tickets, work orders, downtime, cost, last and next maintenance. */
CREATE OR ALTER PROCEDURE Maintenance.usp_AssetSummary
    @AssetTag       NVARCHAR(60),
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    DECLARE @AssetId BIGINT = (SELECT AssetId FROM Asset.vw_AssetRef WHERE TenantId = @TenantId AND AssetTag = @AssetTag);
    IF @AssetId IS NULL THROW 51501, 'ASSET_NOT_FOUND|The asset does not exist.', 1;

    SELECT
        (SELECT COUNT(*) FROM Ticket.Ticket WHERE TenantId = @TenantId AND AssetId = @AssetId) AS TotalTickets,
        (SELECT COUNT(*) FROM Ticket.Ticket WHERE TenantId = @TenantId AND AssetId = @AssetId AND Status NOT IN ('Resolved', 'Closed')) AS OpenTickets,
        (SELECT COUNT(*) FROM Ticket.Ticket WHERE TenantId = @TenantId AND AssetId = @AssetId AND Status IN ('Resolved', 'Closed')) AS ResolvedTickets,
        COUNT(w.WorkOrderId) AS TotalWorkOrders,
        SUM(CASE WHEN w.Status IN ('Open', 'InProgress', 'OnHold') THEN 1 ELSE 0 END) AS OpenWorkOrders,
        SUM(CASE WHEN w.Status = 'Completed' THEN 1 ELSE 0 END) AS CompletedWorkOrders,
        ISNULL(SUM(CASE WHEN w.Status = 'Completed' THEN ISNULL(w.DowntimeMinutes, 0) END), 0) AS DowntimeMinutes,
        ISNULL(SUM(CASE WHEN w.Status = 'Completed' THEN ISNULL(w.LaborCost, 0) + ISNULL(w.PartsCost, 0) + ISNULL(w.OtherCost, 0) END), 0) AS MaintenanceCost,
        MAX(CASE WHEN w.Status = 'Completed' THEN w.CompletedAt END) AS LastMaintenanceAt,
        (SELECT MIN(NextDueDate) FROM Maintenance.[Plan] WHERE TenantId = @TenantId AND AssetId = @AssetId AND IsActive = 1) AS NextPlannedDate
    FROM Maintenance.WorkOrder w
    WHERE w.TenantId = @TenantId AND w.AssetId = @AssetId;
END;
GO
