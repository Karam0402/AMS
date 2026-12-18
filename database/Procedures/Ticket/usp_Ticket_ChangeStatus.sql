/*
  Moves a ticket along the workflow. Rules on top of the configured steps:
  - Assigned needs an assignee; Resolved needs a resolution.
  - Leaving Resolved or Closed for an open status is a reopen: counted, SLA restarted, escalation cleared.
  - On hold pauses the SLA: when work resumes, the SLA time that was left at the hold is counted again from now
    (on the tenant's SLA clock, so nights, days off and holidays do not count). A due time already passed stays.
  - Without @CanWork, only the reporter may close a resolved ticket or reopen it.
  Returns the new status.
*/
CREATE OR ALTER PROCEDURE Ticket.usp_Ticket_ChangeStatus
    @TicketNo        NVARCHAR(60),
    @ToStatus        VARCHAR(12),
    @CanWork         BIT = 0,
    @OnlyMine        BIT = 0,
    @Remarks         NVARCHAR(500) = NULL,
    @Resolution      NVARCHAR(2000) = NULL,
    @RootCause       NVARCHAR(2000) = NULL,
    @ExpectedRowVer  BINARY(8) = NULL,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    BEGIN TRANSACTION;
    DECLARE @Id BIGINT, @RowVer BINARY(8), @Status VARCHAR(12), @Reporter BIGINT, @Assignee BIGINT, @Priority VARCHAR(10),
            @HoldSince DATETIME2(3), @Responded DATETIME2(3), @OldResolution NVARCHAR(2000);
    SELECT @Id = TicketId, @RowVer = RowVer, @Status = Status, @Reporter = ReportedByUserId, @Assignee = AssignedUserId, @Priority = Priority,
           @HoldSince = OnHoldSince, @Responded = FirstRespondedAt, @OldResolution = Resolution
    FROM Ticket.Ticket WITH (UPDLOCK, HOLDLOCK)
    WHERE TenantId = @TenantId AND TicketNo = @TicketNo AND (@OnlyMine = 0 OR ReportedByUserId = @UserId OR AssignedUserId = @UserId);
    IF @Id IS NULL THROW 51601, 'TICKET_NOT_FOUND|The ticket does not exist.', 1;
    IF @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52602, 'TICKET_CHANGED|Someone else changed this ticket. Reload and try again.', 1;

    DECLARE @Custom BIT = CASE WHEN EXISTS (SELECT 1 FROM Ticket.WorkflowTransition WHERE TenantId = @TenantId) THEN 1 ELSE 0 END;
    IF NOT EXISTS (SELECT 1 FROM Ticket.WorkflowTransition WHERE @Custom = 1 AND TenantId = @TenantId AND FromStatus = @Status AND ToStatus = @ToStatus)
       AND NOT EXISTS (SELECT 1 FROM Ticket.fn_WorkflowDefaults() WHERE @Custom = 0 AND FromStatus = @Status AND ToStatus = @ToStatus)
        THROW 52603, 'INVALID_TRANSITION|The workflow does not allow this status change.', 1;

    DECLARE @Reopen BIT = CASE WHEN @Status IN ('Resolved', 'Closed') AND @ToStatus NOT IN ('Resolved', 'Closed') THEN 1 ELSE 0 END;
    IF @CanWork = 0 AND NOT (@Reporter = @UserId AND (@Reopen = 1 OR (@Status = 'Resolved' AND @ToStatus = 'Closed')))
        THROW 53601, 'AGENT_ONLY|Only support agents can make this change. You can close or reopen your own resolved tickets.', 1;
    IF @ToStatus = 'Assigned' AND @Assignee IS NULL
        THROW 52604, 'ASSIGNEE_REQUIRED|Assign the ticket to someone first.', 1;
    SET @Resolution = NULLIF(LTRIM(RTRIM(@Resolution)), N'');
    IF @ToStatus = 'Resolved' AND @Resolution IS NULL AND @OldResolution IS NULL
        THROW 50611, 'RESOLUTION_REQUIRED|Describe how the ticket was resolved.', 1;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    DECLARE @Resuming BIT = CASE WHEN @Status = 'OnHold' AND @HoldSince IS NOT NULL THEN 1 ELSE 0 END;
    DECLARE @HeldMinutes INT = CASE WHEN @Resuming = 1 THEN Ticket.fn_SlaMinutesBetween(@TenantId, @HoldSince, @Now) ELSE 0 END;
    DECLARE @ResponseDue DATETIME2(3), @ResolutionDue DATETIME2(3);
    SELECT @ResponseDue = ResponseDueAt, @ResolutionDue = ResolutionDueAt FROM Ticket.Ticket WHERE TicketId = @Id;
    IF @Resuming = 1
    BEGIN
        IF @Responded IS NULL AND @HoldSince < @ResponseDue
            SET @ResponseDue = Ticket.fn_SlaAddMinutes(@TenantId, @Now, Ticket.fn_SlaMinutesBetween(@TenantId, @HoldSince, @ResponseDue));
        IF @HoldSince < @ResolutionDue
            SET @ResolutionDue = Ticket.fn_SlaAddMinutes(@TenantId, @Now, Ticket.fn_SlaMinutesBetween(@TenantId, @HoldSince, @ResolutionDue));
    END;
    DECLARE @Resolve INT = (SELECT ISNULL(s.ResolutionMinutes, d.ResolutionMinutes) FROM Ticket.fn_SlaDefaults() d
                            LEFT JOIN Ticket.SlaPolicy s ON s.TenantId = @TenantId AND s.Priority = d.Priority WHERE d.Priority = @Priority);

    UPDATE Ticket.Ticket
    SET Status = @ToStatus,
        FirstRespondedAt = CASE WHEN FirstRespondedAt IS NULL AND @CanWork = 1 THEN @Now ELSE FirstRespondedAt END,
        OnHoldSince = CASE WHEN @ToStatus = 'OnHold' THEN @Now ELSE NULL END,
        OnHoldMinutes = OnHoldMinutes + @HeldMinutes,
        ResponseDueAt = @ResponseDue,
        ResolutionDueAt = CASE WHEN @Reopen = 1 THEN Ticket.fn_SlaAddMinutes(@TenantId, @Now, @Resolve) ELSE @ResolutionDue END,
        ResolvedAt = CASE WHEN @ToStatus = 'Resolved' THEN @Now WHEN @Reopen = 1 THEN NULL ELSE ResolvedAt END,
        ClosedAt = CASE WHEN @ToStatus = 'Closed' THEN @Now WHEN @Reopen = 1 THEN NULL ELSE ClosedAt END,
        Resolution = CASE WHEN @Resolution IS NOT NULL THEN @Resolution ELSE Resolution END,
        RootCause = CASE WHEN NULLIF(LTRIM(RTRIM(@RootCause)), N'') IS NOT NULL THEN @RootCause ELSE RootCause END,
        ReopenCount = ReopenCount + @Reopen,
        EscalationLevel = CASE WHEN @Reopen = 1 THEN 0 ELSE EscalationLevel END,
        ModifiedBy = @UserId, ModifiedAt = @Now
    WHERE TicketId = @Id;

    INSERT INTO Ticket.TicketEvent (TenantId, TicketId, EventType, FromStatus, ToStatus, Remarks, CreatedBy, CreatedAt)
    VALUES (@TenantId, @Id, CASE WHEN @Reopen = 1 THEN 'Reopened' ELSE 'StatusChanged' END, @Status, @ToStatus, @Remarks, @UserId, @Now);

    DECLARE @Old NVARCHAR(MAX) = (SELECT @Status AS status FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    DECLARE @New NVARCHAR(MAX) = (SELECT @ToStatus AS status, @Resolution AS resolution, @RootCause AS rootCause FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Ticket', @EntityType = N'Ticket', @EntityId = @TicketNo, @Action = 'StatusChange',
         @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT @ToStatus AS Status;
END;
GO
