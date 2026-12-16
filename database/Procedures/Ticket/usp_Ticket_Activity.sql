/* A ticket's comments (internal notes only when @IncludeInternal) and its events, oldest first. */
CREATE OR ALTER PROCEDURE Ticket.usp_Ticket_Activity
    @TicketNo         NVARCHAR(60),
    @OnlyMine         BIT = 0,
    @IncludeInternal  BIT = 0,
    @TenantId         INT,
    @UserId           BIGINT,
    @CorrelationId    VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    DECLARE @Id BIGINT = (SELECT TicketId FROM Ticket.Ticket WHERE TenantId = @TenantId AND TicketNo = @TicketNo
                          AND (@OnlyMine = 0 OR ReportedByUserId = @UserId OR AssignedUserId = @UserId));
    IF @Id IS NULL THROW 51601, 'TICKET_NOT_FOUND|The ticket does not exist.', 1;

    SELECT TOP (1000) c.CommentId, c.Body, c.IsInternal, u.DisplayName AS AuthorName, c.CreatedAt
    FROM Ticket.TicketComment c LEFT JOIN Security.UserAccount u ON u.UserId = c.CreatedBy
    WHERE c.TenantId = @TenantId AND c.TicketId = @Id AND (@IncludeInternal = 1 OR c.IsInternal = 0)
    ORDER BY c.CommentId;

    SELECT TOP (1000) e.EventId, e.EventType, e.FromStatus, e.ToStatus, fu.DisplayName AS FromUserName, tu.DisplayName AS ToUserName,
           e.Remarks, cb.DisplayName AS ByName, e.CreatedAt
    FROM Ticket.TicketEvent e
    LEFT JOIN Security.UserAccount fu ON fu.UserId = e.FromUserId
    LEFT JOIN Security.UserAccount tu ON tu.UserId = e.ToUserId
    LEFT JOIN Security.UserAccount cb ON cb.UserId = e.CreatedBy
    WHERE e.TenantId = @TenantId AND e.TicketId = @Id
    ORDER BY e.EventId;
END;
GO
