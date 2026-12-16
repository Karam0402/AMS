/* SLA compliance per category and priority for tickets raised between two dates. */
CREATE OR ALTER PROCEDURE Reporting.usp_SlaCompliance
    @FromDate        DATE = NULL,
    @ToDate          DATE = NULL,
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
    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    SELECT TOP (@MaxRows) c.Name AS Category, t.Priority, COUNT(*) AS Raised,
           SUM(CASE WHEN t.ResolvedAt IS NOT NULL THEN 1 ELSE 0 END) AS Resolved,
           SUM(CASE WHEN t.Status NOT IN ('Resolved', 'Closed') THEN 1 ELSE 0 END) AS StillOpen,
           CAST(ROUND(100.0 * SUM(CASE WHEN ISNULL(t.FirstRespondedAt, @Now) <= t.ResponseDueAt THEN 1 ELSE 0 END) / COUNT(*), 1) AS DECIMAL(5,1)) AS ResponseMetPercent,
           CAST(ROUND(100.0 * SUM(CASE WHEN (CASE WHEN t.Status = 'OnHold' THEN t.OnHoldSince ELSE ISNULL(t.ResolvedAt, @Now) END) <= t.ResolutionDueAt THEN 1 ELSE 0 END) / COUNT(*), 1) AS DECIMAL(5,1)) AS ResolutionMetPercent,
           CAST(AVG(DATEDIFF(MINUTE, t.CreatedAt, t.ResolvedAt) / 60.0) AS DECIMAL(10,1)) AS AvgHoursToResolve,
           SUM(CASE WHEN t.EscalationLevel > 0 THEN 1 ELSE 0 END) AS Escalated,
           SUM(CASE WHEN t.ReopenCount > 0 THEN 1 ELSE 0 END) AS Reopened
    FROM Ticket.Ticket t
    INNER JOIN Ticket.Category c ON c.CategoryId = t.CategoryId
    WHERE t.TenantId = @TenantId AND CAST(t.CreatedAt AS DATE) BETWEEN @FromDate AND @ToDate
    GROUP BY c.Name, t.Priority
    ORDER BY c.Name, CASE t.Priority WHEN 'Critical' THEN 1 WHEN 'High' THEN 2 WHEN 'Medium' THEN 3 ELSE 4 END;
END;
GO
