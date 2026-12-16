/* One work order. */
CREATE OR ALTER PROCEDURE Maintenance.usp_WorkOrder_Get
    @WorkOrderNo    NVARCHAR(60),
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    DECLARE @Today DATE = CAST(SYSUTCDATETIME() AS DATE);

    SELECT w.WorkOrderNo, w.WorkType, w.Title, w.Description, a.AssetTag, a.Name AS AssetName, w.Priority, w.Status, w.DueDate,
           u.UserName AS AssignedUserName, u.DisplayName AS AssignedUserDisplayName, p.Code AS PlanCode, p.Name AS PlanName, t.TicketNo,
           w.StartedAt, w.CompletedAt, w.DowntimeMinutes, w.LaborCost, w.PartsCost, w.OtherCost,
           ISNULL(w.LaborCost, 0) + ISNULL(w.PartsCost, 0) + ISNULL(w.OtherCost, 0) AS TotalCost,
           w.ChecklistJson, w.CompletionNotes, cb.DisplayName AS CreatedByName, w.CreatedAt, w.ModifiedAt, w.RowVer,
           CAST(CASE WHEN w.Status IN ('Open', 'InProgress', 'OnHold') AND w.DueDate < @Today THEN 1 ELSE 0 END AS BIT) AS IsOverdue
    FROM Maintenance.WorkOrder w
    INNER JOIN Asset.vw_AssetRef a ON a.AssetId = w.AssetId AND a.TenantId = @TenantId
    LEFT JOIN Security.UserAccount u ON u.UserId = w.AssignedUserId
    LEFT JOIN Security.UserAccount cb ON cb.UserId = w.CreatedBy
    LEFT JOIN Maintenance.[Plan] p ON p.PlanId = w.PlanId
    LEFT JOIN Ticket.Ticket t ON t.TicketId = w.TicketId
    WHERE w.TenantId = @TenantId AND w.WorkOrderNo = @WorkOrderNo;
END;
GO
