/*
  Background job, per tenant. Open tickets (not on hold) past their resolution target go to escalation level 1; past it
  by another half of the original window, level 2. Unanswered tickets past the response target are flagged level 1 too.
  Returns how many tickets were escalated.
*/
CREATE OR ALTER PROCEDURE Ticket.usp_Ticket_EscalateDue
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();

    DECLARE @Due TABLE (TicketId BIGINT PRIMARY KEY, NewLevel TINYINT, EscalateTo BIGINT, Reason NVARCHAR(100));
    INSERT INTO @Due
    SELECT t.TicketId,
           CASE WHEN @Now > DATEADD(MINUTE, DATEDIFF(MINUTE, t.CreatedAt, t.ResolutionDueAt) / 2, t.ResolutionDueAt) THEN 2 ELSE 1 END,
           c.EscalationUserId,
           CASE WHEN @Now > t.ResolutionDueAt THEN N'Resolution target missed' ELSE N'Response target missed' END
    FROM Ticket.Ticket t
    INNER JOIN Ticket.Category c ON c.CategoryId = t.CategoryId
    WHERE t.TenantId = @TenantId AND t.Status IN ('New', 'Assigned', 'InProgress')
      AND (@Now > t.ResolutionDueAt OR (t.FirstRespondedAt IS NULL AND @Now > t.ResponseDueAt));
    -- Response-only breaches stop at level 1.
    UPDATE d SET NewLevel = 1 FROM @Due d INNER JOIN Ticket.Ticket t ON t.TicketId = d.TicketId WHERE @Now <= t.ResolutionDueAt;
    DELETE d FROM @Due d INNER JOIN Ticket.Ticket t ON t.TicketId = d.TicketId WHERE t.EscalationLevel >= d.NewLevel;

    BEGIN TRANSACTION;
    UPDATE t
    SET EscalationLevel = d.NewLevel, EscalatedAt = @Now, EscalatedToUserId = ISNULL(d.EscalateTo, t.EscalatedToUserId), ModifiedAt = @Now
    FROM Ticket.Ticket t INNER JOIN @Due d ON d.TicketId = t.TicketId;
    INSERT INTO Ticket.TicketEvent (TenantId, TicketId, EventType, ToUserId, Remarks, CreatedBy, CreatedAt)
    SELECT @TenantId, TicketId, 'Escalated', EscalateTo, CONCAT(N'Level ', NewLevel, N' (automatic): ', Reason), NULL, @Now FROM @Due;
    COMMIT;

    SELECT COUNT(*) AS Escalated FROM @Due;
END;
GO
