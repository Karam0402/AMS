/* Raises a ticket's escalation level by one (up to 3) and records who it went to: the category's escalation contact. */
CREATE OR ALTER PROCEDURE Ticket.usp_Ticket_Escalate
    @TicketNo       NVARCHAR(60),
    @Remarks        NVARCHAR(500) = NULL,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    BEGIN TRANSACTION;
    DECLARE @Id BIGINT, @Status VARCHAR(12), @Level TINYINT, @To BIGINT;
    SELECT @Id = t.TicketId, @Status = t.Status, @Level = t.EscalationLevel, @To = c.EscalationUserId
    FROM Ticket.Ticket t WITH (UPDLOCK, HOLDLOCK)
    INNER JOIN Ticket.Category c ON c.CategoryId = t.CategoryId
    WHERE t.TenantId = @TenantId AND t.TicketNo = @TicketNo;
    IF @Id IS NULL THROW 51601, 'TICKET_NOT_FOUND|The ticket does not exist.', 1;
    IF @Status IN ('Resolved', 'Closed') THROW 52606, 'TICKET_DONE|A resolved or closed ticket cannot be escalated.', 1;
    IF @Level >= 3 THROW 52607, 'MAX_ESCALATION|The ticket is already at the highest escalation level.', 1;

    UPDATE Ticket.Ticket
    SET EscalationLevel = EscalationLevel + 1, EscalatedAt = SYSUTCDATETIME(), EscalatedToUserId = ISNULL(@To, EscalatedToUserId),
        ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
    WHERE TicketId = @Id;
    INSERT INTO Ticket.TicketEvent (TenantId, TicketId, EventType, ToUserId, Remarks, CreatedBy)
    VALUES (@TenantId, @Id, 'Escalated', @To, CONCAT(N'Level ', @Level + 1, CASE WHEN @Remarks IS NULL THEN N'' ELSE N': ' + @Remarks END), @UserId);
    DECLARE @New NVARCHAR(MAX) = (SELECT @Level + 1 AS escalationLevel, @To AS escalatedToUserId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Ticket', @EntityType = N'Ticket', @EntityId = @TicketNo, @Action = 'Update',
         @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
END;
GO
