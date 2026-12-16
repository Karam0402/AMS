/* One ticket with its SLA state, plus the statuses the workflow allows next. @OnlyMine hides tickets the caller neither reported nor works on. */
CREATE OR ALTER PROCEDURE Ticket.usp_Ticket_Get
    @TicketNo       NVARCHAR(60),
    @OnlyMine       BIT = 0,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();

    SELECT t.TicketNo, t.Title, t.Description, c.Code AS CategoryCode, c.Name AS CategoryName, t.Priority, t.Severity, t.Status,
           a.AssetTag, a.Name AS AssetName, r.UserName AS ReportedByUserName, r.DisplayName AS ReportedByName,
           u.UserName AS AssignedUserName, u.DisplayName AS AssignedUserDisplayName, e.DisplayName AS EscalatedToName,
           t.ResponseDueAt, t.ResolutionDueAt, t.FirstRespondedAt, t.ResolvedAt, t.ClosedAt, t.OnHoldSince, t.OnHoldMinutes,
           t.ReopenCount, t.EscalationLevel, t.EscalatedAt, t.RootCause, t.Resolution, t.CreatedAt, t.ModifiedAt, t.RowVer,
           CAST(CASE WHEN ISNULL(t.FirstRespondedAt, @Now) > t.ResponseDueAt THEN 1 ELSE 0 END AS BIT) AS ResponseBreached,
           CAST(CASE WHEN (CASE WHEN t.Status = 'OnHold' THEN t.OnHoldSince ELSE ISNULL(t.ResolvedAt, @Now) END) > t.ResolutionDueAt THEN 1 ELSE 0 END AS BIT) AS ResolutionBreached,
           CAST(CASE WHEN t.ReportedByUserId = @UserId THEN 1 ELSE 0 END AS BIT) AS IsReporter
    FROM Ticket.Ticket t
    INNER JOIN Ticket.Category c ON c.CategoryId = t.CategoryId
    LEFT JOIN Asset.vw_AssetRef a ON a.AssetId = t.AssetId AND a.TenantId = @TenantId
    LEFT JOIN Security.UserAccount r ON r.UserId = t.ReportedByUserId
    LEFT JOIN Security.UserAccount u ON u.UserId = t.AssignedUserId
    LEFT JOIN Security.UserAccount e ON e.UserId = t.EscalatedToUserId
    WHERE t.TenantId = @TenantId AND t.TicketNo = @TicketNo
      AND (@OnlyMine = 0 OR t.ReportedByUserId = @UserId OR t.AssignedUserId = @UserId);

    DECLARE @Status VARCHAR(12) = (SELECT Status FROM Ticket.Ticket WHERE TenantId = @TenantId AND TicketNo = @TicketNo);
    DECLARE @Custom BIT = CASE WHEN EXISTS (SELECT 1 FROM Ticket.WorkflowTransition WHERE TenantId = @TenantId) THEN 1 ELSE 0 END;
    SELECT ToStatus FROM Ticket.WorkflowTransition WHERE @Custom = 1 AND TenantId = @TenantId AND FromStatus = @Status
    UNION
    SELECT ToStatus FROM Ticket.fn_WorkflowDefaults() WHERE @Custom = 0 AND FromStatus = @Status;
END;
GO
