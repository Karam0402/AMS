/*
  Ticket figures: open by status and priority, unassigned, SLA breaches and escalations among open tickets, raised and
  resolved in the last 30 days with average resolution hours and SLA compliance, and a 14-day raised/resolved trend.
*/
CREATE OR ALTER PROCEDURE Ticket.usp_Dashboard
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    DECLARE @Since DATETIME2(3) = DATEADD(DAY, -30, @Now);

    SELECT
        SUM(CASE WHEN Status NOT IN ('Resolved', 'Closed') THEN 1 ELSE 0 END) AS OpenCount,
        SUM(CASE WHEN Status = 'New' THEN 1 ELSE 0 END) AS NewCount,
        SUM(CASE WHEN Status = 'Assigned' THEN 1 ELSE 0 END) AS AssignedCount,
        SUM(CASE WHEN Status = 'InProgress' THEN 1 ELSE 0 END) AS InProgressCount,
        SUM(CASE WHEN Status = 'OnHold' THEN 1 ELSE 0 END) AS OnHoldCount,
        SUM(CASE WHEN Status = 'Resolved' THEN 1 ELSE 0 END) AS ResolvedCount,
        SUM(CASE WHEN Status NOT IN ('Resolved', 'Closed') AND AssignedUserId IS NULL THEN 1 ELSE 0 END) AS UnassignedCount,
        SUM(CASE WHEN Status NOT IN ('Resolved', 'Closed') AND (CASE WHEN Status = 'OnHold' THEN OnHoldSince ELSE @Now END) > ResolutionDueAt THEN 1 ELSE 0 END) AS BreachedCount,
        SUM(CASE WHEN Status NOT IN ('Resolved', 'Closed') AND EscalationLevel > 0 THEN 1 ELSE 0 END) AS EscalatedCount,
        SUM(CASE WHEN Status NOT IN ('Resolved', 'Closed') AND Priority = 'Critical' THEN 1 ELSE 0 END) AS OpenCritical,
        SUM(CASE WHEN Status NOT IN ('Resolved', 'Closed') AND Priority = 'High' THEN 1 ELSE 0 END) AS OpenHigh,
        SUM(CASE WHEN Status NOT IN ('Resolved', 'Closed') AND Priority = 'Medium' THEN 1 ELSE 0 END) AS OpenMedium,
        SUM(CASE WHEN Status NOT IN ('Resolved', 'Closed') AND Priority = 'Low' THEN 1 ELSE 0 END) AS OpenLow,
        SUM(CASE WHEN CreatedAt >= @Since THEN 1 ELSE 0 END) AS Raised30Days,
        SUM(CASE WHEN ResolvedAt >= @Since THEN 1 ELSE 0 END) AS Resolved30Days,
        CAST(AVG(CASE WHEN ResolvedAt >= @Since THEN (DATEDIFF(MINUTE, CreatedAt, ResolvedAt) - OnHoldMinutes) / 60.0 END) AS DECIMAL(10,1)) AS AvgResolutionHours,
        CAST(100.0 * SUM(CASE WHEN ResolvedAt >= @Since AND ResolvedAt <= ResolutionDueAt THEN 1 ELSE 0 END) / NULLIF(SUM(CASE WHEN ResolvedAt >= @Since THEN 1 ELSE 0 END), 0) AS DECIMAL(5,1)) AS SlaCompliancePercent,
        SUM(CASE WHEN ReopenCount > 0 AND CreatedAt >= @Since THEN 1 ELSE 0 END) AS Reopened30Days
    FROM Ticket.Ticket
    WHERE TenantId = @TenantId;

    ;WITH Days AS (SELECT CAST(DATEADD(DAY, -n, @Now) AS DATE) AS Day FROM (VALUES (0),(1),(2),(3),(4),(5),(6),(7),(8),(9),(10),(11),(12),(13)) v (n))
    SELECT d.Day,
           (SELECT COUNT(*) FROM Ticket.Ticket t WHERE t.TenantId = @TenantId AND CAST(t.CreatedAt AS DATE) = d.Day) AS Raised,
           (SELECT COUNT(*) FROM Ticket.Ticket t WHERE t.TenantId = @TenantId AND CAST(t.ResolvedAt AS DATE) = d.Day) AS Resolved
    FROM Days d ORDER BY d.Day;

    SELECT TOP (8) c.Name AS CategoryName, COUNT(*) AS OpenCount
    FROM Ticket.Ticket t INNER JOIN Ticket.Category c ON c.CategoryId = t.CategoryId
    WHERE t.TenantId = @TenantId AND t.Status NOT IN ('Resolved', 'Closed')
    GROUP BY c.Name ORDER BY OpenCount DESC;
END;
GO
