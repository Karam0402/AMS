/*
  Work orders, paged. @Status 'Active' means Open, InProgress or OnHold. @Overdue: active and past the due date.
  @AssignedToMe limits to the caller's work orders.
*/
CREATE OR ALTER PROCEDURE Maintenance.usp_WorkOrder_Search
    @Search         NVARCHAR(100) = NULL,
    @Status         VARCHAR(12) = NULL,
    @WorkType       VARCHAR(12) = NULL,
    @AssetTag       NVARCHAR(60) = NULL,
    @AssignedToMe   BIT = 0,
    @Overdue        BIT = 0,
    @DueWithinDays  INT = NULL,
    @PageNumber     INT = 1,
    @PageSize       INT = 25,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @PageNumber < 1 SET @PageNumber = 1;
    IF @PageSize NOT BETWEEN 1 AND 200 SET @PageSize = 25;
    DECLARE @Today DATE = CAST(SYSUTCDATETIME() AS DATE);
    DECLARE @Like NVARCHAR(210) = CASE WHEN @Search IS NULL THEN NULL
        ELSE REPLACE(REPLACE(REPLACE(@Search, N'[', N'[[]'), N'%', N'[%]'), N'_', N'[_]') + N'%' END;

    SELECT w.WorkOrderId INTO #Hit
    FROM Maintenance.WorkOrder w
    INNER JOIN Asset.vw_AssetRef a ON a.AssetId = w.AssetId AND a.TenantId = @TenantId
    WHERE w.TenantId = @TenantId
      AND (@Status IS NULL OR (@Status = 'Active' AND w.Status IN ('Open', 'InProgress', 'OnHold')) OR w.Status = @Status)
      AND (@WorkType IS NULL OR w.WorkType = @WorkType)
      AND (@AssetTag IS NULL OR a.AssetTag = @AssetTag)
      AND (@AssignedToMe = 0 OR w.AssignedUserId = @UserId)
      AND (@Overdue = 0 OR (w.Status IN ('Open', 'InProgress', 'OnHold') AND w.DueDate < @Today))
      AND (@DueWithinDays IS NULL OR (w.Status IN ('Open', 'InProgress', 'OnHold') AND w.DueDate <= DATEADD(DAY, @DueWithinDays, @Today)))
      AND (@Like IS NULL OR w.WorkOrderNo LIKE @Like OR w.Title LIKE N'%' + @Like OR a.AssetTag LIKE @Like)
    OPTION (RECOMPILE);

    SELECT w.WorkOrderNo, w.WorkType, w.Title, a.AssetTag, a.Name AS AssetName, w.Priority, w.Status, w.DueDate,
           u.DisplayName AS AssignedUserDisplayName, p.Code AS PlanCode, t.TicketNo,
           CAST(CASE WHEN w.Status IN ('Open', 'InProgress', 'OnHold') AND w.DueDate < @Today THEN 1 ELSE 0 END AS BIT) AS IsOverdue,
           ISNULL(w.LaborCost, 0) + ISNULL(w.PartsCost, 0) + ISNULL(w.OtherCost, 0) AS TotalCost, w.CompletedAt
    FROM #Hit h
    INNER JOIN Maintenance.WorkOrder w ON w.WorkOrderId = h.WorkOrderId
    INNER JOIN Asset.vw_AssetRef a ON a.AssetId = w.AssetId AND a.TenantId = @TenantId
    LEFT JOIN Security.UserAccount u ON u.UserId = w.AssignedUserId
    LEFT JOIN Maintenance.[Plan] p ON p.PlanId = w.PlanId
    LEFT JOIN Ticket.Ticket t ON t.TicketId = w.TicketId
    ORDER BY CASE WHEN w.Status IN ('Open', 'InProgress', 'OnHold') THEN 0 ELSE 1 END, w.DueDate, w.WorkOrderId DESC
    OFFSET (@PageNumber - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY;

    SELECT COUNT_BIG(*) FROM #Hit;
END;
GO
