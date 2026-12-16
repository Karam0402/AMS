/*
  Adds a comment. Internal notes need @CanWork and are hidden from people who can only raise tickets.
  An agent's public reply counts as the first response. Returns the new comment's id.
*/
CREATE OR ALTER PROCEDURE Ticket.usp_Ticket_Comment
    @TicketNo       NVARCHAR(60),
    @Body           NVARCHAR(4000),
    @IsInternal     BIT = 0,
    @CanWork        BIT = 0,
    @OnlyMine       BIT = 0,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @IsInternal = 1 AND @CanWork = 0 THROW 53602, 'AGENT_ONLY|Only support agents can add internal notes.', 1;

    DECLARE @Id BIGINT, @Status VARCHAR(12), @Reporter BIGINT;
    SELECT @Id = TicketId, @Status = Status, @Reporter = ReportedByUserId FROM Ticket.Ticket
    WHERE TenantId = @TenantId AND TicketNo = @TicketNo AND (@OnlyMine = 0 OR ReportedByUserId = @UserId OR AssignedUserId = @UserId);
    IF @Id IS NULL THROW 51601, 'TICKET_NOT_FOUND|The ticket does not exist.', 1;
    IF @Status = 'Closed' THROW 52605, 'TICKET_CLOSED|Reopen the ticket to comment on it.', 1;

    BEGIN TRANSACTION;
    INSERT INTO Ticket.TicketComment (TenantId, TicketId, Body, IsInternal, CreatedBy) VALUES (@TenantId, @Id, @Body, @IsInternal, @UserId);
    DECLARE @CommentId BIGINT = SCOPE_IDENTITY();
    UPDATE Ticket.Ticket
    SET FirstRespondedAt = CASE WHEN FirstRespondedAt IS NULL AND @CanWork = 1 AND @IsInternal = 0 AND ISNULL(@Reporter, 0) <> @UserId THEN SYSUTCDATETIME() ELSE FirstRespondedAt END,
        ModifiedAt = SYSUTCDATETIME()
    WHERE TicketId = @Id;
    COMMIT;
    SELECT @CommentId AS CommentId;
END;
GO
