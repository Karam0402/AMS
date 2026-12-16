/* Work orders due between two dates, with status, technician, cost and downtime. @Status: a status, or Active. */
CREATE OR ALTER PROCEDURE Reporting.usp_WorkOrders
    @FromDate        DATE = NULL,
    @ToDate          DATE = NULL,
    @LocationCode    NVARCHAR(50) = NULL,
    @CategoryCode    NVARCHAR(50) = NULL,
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
    DECLARE @Today DATE = CAST(SYSUTCDATETIME() AS DATE);
    SELECT TOP (@MaxRows) w.WorkOrderNo, w.WorkType, w.Title, a.AssetTag, a.Name AS AssetName, w.Priority, w.Status, w.DueDate,
           CAST(CASE WHEN w.Status IN ('Open', 'InProgress', 'OnHold') AND w.DueDate < @Today THEN 1 ELSE 0 END AS BIT) AS Overdue,
           u.DisplayName AS Technician, p.Code AS PlanCode, t.TicketNo, w.StartedAt, w.CompletedAt, w.DowntimeMinutes,
           w.LaborCost, w.PartsCost, w.OtherCost, ISNULL(w.LaborCost, 0) + ISNULL(w.PartsCost, 0) + ISNULL(w.OtherCost, 0) AS TotalCost
    FROM Maintenance.WorkOrder w
    INNER JOIN Asset.Asset a ON a.AssetId = w.AssetId
    LEFT JOIN Security.UserAccount u ON u.UserId = w.AssignedUserId
    LEFT JOIN Maintenance.[Plan] p ON p.PlanId = w.PlanId
    LEFT JOIN Ticket.Ticket t ON t.TicketId = w.TicketId
    WHERE w.TenantId = @TenantId AND w.DueDate BETWEEN @FromDate AND @ToDate
      AND (@Status IS NULL OR (@Status = 'Active' AND w.Status IN ('Open', 'InProgress', 'OnHold')) OR w.Status = @Status)
      AND (@LocationCode IS NULL OR a.LocationId IN (SELECT LocationId FROM Reporting.fn_LocationTree(@TenantId, @LocationCode)))
      AND (@CategoryCode IS NULL OR a.CategoryId IN (SELECT CategoryId FROM Reporting.fn_CategoryTree(@TenantId, @CategoryCode)))
    ORDER BY w.DueDate DESC, w.WorkOrderNo
    OPTION (RECOMPILE, MAXRECURSION 20);
END;
GO
