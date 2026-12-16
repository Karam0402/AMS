/* Tickets raised between two dates with SLA outcome. @Status: a status, or Open. */
CREATE OR ALTER PROCEDURE Reporting.usp_Tickets
    @FromDate        DATE = NULL,
    @ToDate          DATE = NULL,
    @Status          VARCHAR(12) = NULL,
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
    SELECT TOP (@MaxRows) t.TicketNo, t.Title, c.Name AS Category, t.Priority, t.Severity, t.Status, a.AssetTag,
           r.DisplayName AS ReportedBy, u.DisplayName AS Assignee, t.CreatedAt AS RaisedAt, t.FirstRespondedAt, t.ResolvedAt, t.ClosedAt,
           CAST(CASE WHEN ISNULL(t.FirstRespondedAt, @Now) > t.ResponseDueAt THEN 0 ELSE 1 END AS BIT) AS ResponseMet,
           CAST(CASE WHEN (CASE WHEN t.Status = 'OnHold' THEN t.OnHoldSince ELSE ISNULL(t.ResolvedAt, @Now) END) > t.ResolutionDueAt THEN 0 ELSE 1 END AS BIT) AS ResolutionMet,
           CAST(DATEDIFF(MINUTE, t.CreatedAt, t.ResolvedAt) / 60.0 AS DECIMAL(10,1)) AS HoursToResolve,
           t.OnHoldMinutes, t.EscalationLevel, t.ReopenCount, t.RootCause
    FROM Ticket.Ticket t
    INNER JOIN Ticket.Category c ON c.CategoryId = t.CategoryId
    LEFT JOIN Asset.Asset a ON a.AssetId = t.AssetId
    LEFT JOIN Security.UserAccount r ON r.UserId = t.ReportedByUserId
    LEFT JOIN Security.UserAccount u ON u.UserId = t.AssignedUserId
    WHERE t.TenantId = @TenantId AND CAST(t.CreatedAt AS DATE) BETWEEN @FromDate AND @ToDate
      AND (@Status IS NULL OR (@Status = 'Open' AND t.Status NOT IN ('Resolved', 'Closed')) OR t.Status = @Status)
    ORDER BY t.CreatedAt DESC
    OPTION (RECOMPILE);
END;
GO
