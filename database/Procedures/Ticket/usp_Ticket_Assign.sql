/* Assigns a ticket (or clears the assignee with NULL). A New ticket becomes Assigned. Counts as the first response. */
CREATE OR ALTER PROCEDURE Ticket.usp_Ticket_Assign
    @TicketNo          NVARCHAR(60),
    @AssignedUserName  NVARCHAR(100) = NULL,
    @Remarks           NVARCHAR(500) = NULL,
    @ExpectedRowVer    BINARY(8) = NULL,
    @TenantId          INT,
    @UserId            BIGINT,
    @CorrelationId     VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    DECLARE @NewUser BIGINT = NULL;
    IF @AssignedUserName IS NOT NULL
    BEGIN
        SET @NewUser = (SELECT UserId FROM Security.UserAccount WHERE TenantId = @TenantId AND NormalizedUserName = UPPER(@AssignedUserName) AND IsActive = 1);
        IF @NewUser IS NULL THROW 50602, 'UNKNOWN_USER|The assignee does not exist or is inactive.', 1;
    END;

    BEGIN TRANSACTION;
    DECLARE @Id BIGINT, @RowVer BINARY(8), @Status VARCHAR(12), @OldUser BIGINT;
    SELECT @Id = TicketId, @RowVer = RowVer, @Status = Status, @OldUser = AssignedUserId
    FROM Ticket.Ticket WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND TicketNo = @TicketNo;
    IF @Id IS NULL THROW 51601, 'TICKET_NOT_FOUND|The ticket does not exist.', 1;
    IF @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52602, 'TICKET_CHANGED|Someone else changed this ticket. Reload and try again.', 1;
    IF @Status = 'Closed' THROW 52605, 'TICKET_CLOSED|Reopen the ticket before reassigning it.', 1;
    IF @NewUser IS NULL AND @Status = 'Assigned' THROW 52604, 'ASSIGNEE_REQUIRED|An assigned ticket needs an assignee. Change its status first.', 1;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    DECLARE @NewStatus VARCHAR(12) = CASE WHEN @Status = 'New' AND @NewUser IS NOT NULL THEN 'Assigned' ELSE @Status END;
    UPDATE Ticket.Ticket
    SET AssignedUserId = @NewUser, Status = @NewStatus, FirstRespondedAt = ISNULL(FirstRespondedAt, @Now), ModifiedBy = @UserId, ModifiedAt = @Now
    WHERE TicketId = @Id;
    INSERT INTO Ticket.TicketEvent (TenantId, TicketId, EventType, FromStatus, ToStatus, FromUserId, ToUserId, Remarks, CreatedBy, CreatedAt)
    VALUES (@TenantId, @Id, 'Assigned', @Status, @NewStatus, @OldUser, @NewUser, @Remarks, @UserId, @Now);

    DECLARE @Old NVARCHAR(MAX) = (SELECT @OldUser AS assignedUserId, @Status AS status FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    DECLARE @New NVARCHAR(MAX) = (SELECT @NewUser AS assignedUserId, @NewStatus AS status FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Ticket', @EntityType = N'Ticket', @EntityId = @TicketNo, @Action = 'Update',
         @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
END;
GO
