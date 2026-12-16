/*
  Saves SLA targets (@SlaJson: [{"priority":"High","responseMinutes":60,"resolutionMinutes":480}, ...]) and the workflow
  (@TransitionsJson: [{"from":"New","to":"Assigned"}, ...]; NULL keeps it, "[]" restores the built-in workflow).
  Fixed rules: nothing returns to New, Closed is reached only from Resolved, and Resolved -> Closed must exist.
*/
CREATE OR ALTER PROCEDURE Ticket.usp_Settings_Save
    @SlaJson          NVARCHAR(MAX) = NULL,
    @TransitionsJson  NVARCHAR(MAX) = NULL,
    @TenantId         INT,
    @UserId           BIGINT,
    @CorrelationId    VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @Sla TABLE (Priority VARCHAR(10) PRIMARY KEY, ResponseMinutes INT, ResolutionMinutes INT);
    IF @SlaJson IS NOT NULL
    BEGIN
        IF ISJSON(@SlaJson) = 0 THROW 50603, 'INVALID_SLA|The SLA targets are not valid.', 1;
        INSERT INTO @Sla
        SELECT j.priority, j.responseMinutes, j.resolutionMinutes
        FROM OPENJSON(@SlaJson) WITH (priority VARCHAR(10), responseMinutes INT, resolutionMinutes INT) j;
        IF EXISTS (SELECT 1 FROM @Sla WHERE Priority NOT IN ('Critical', 'High', 'Medium', 'Low')
                   OR ResponseMinutes NOT BETWEEN 5 AND 43200 OR ResolutionMinutes NOT BETWEEN 15 AND 525600 OR ResponseMinutes > ResolutionMinutes)
            THROW 50603, 'INVALID_SLA|Response must be 5 minutes to 30 days, resolution 15 minutes to 1 year, and response no longer than resolution.', 1;
    END;

    DECLARE @Flow TABLE (FromStatus VARCHAR(12), ToStatus VARCHAR(12), PRIMARY KEY (FromStatus, ToStatus));
    IF @TransitionsJson IS NOT NULL
    BEGIN
        IF ISJSON(@TransitionsJson) = 0 THROW 50604, 'INVALID_WORKFLOW|The workflow is not valid.', 1;
        INSERT INTO @Flow
        SELECT DISTINCT j.[from], j.[to] FROM OPENJSON(@TransitionsJson) WITH ([from] VARCHAR(12), [to] VARCHAR(12)) j;
        IF EXISTS (SELECT 1 FROM @Flow WHERE FromStatus NOT IN ('New', 'Assigned', 'InProgress', 'OnHold', 'Resolved', 'Closed')
                   OR ToStatus NOT IN ('Assigned', 'InProgress', 'OnHold', 'Resolved', 'Closed') OR FromStatus = ToStatus)
            THROW 50604, 'INVALID_WORKFLOW|A step uses an unknown status, returns to New, or goes nowhere.', 1;
        IF EXISTS (SELECT 1 FROM @Flow WHERE ToStatus = 'Closed' AND FromStatus <> 'Resolved')
            THROW 50605, 'CLOSE_FROM_RESOLVED|Tickets can be closed only after they are resolved.', 1;
        IF EXISTS (SELECT 1 FROM @Flow) AND NOT EXISTS (SELECT 1 FROM @Flow WHERE FromStatus = 'Resolved' AND ToStatus = 'Closed')
            THROW 50606, 'CLOSE_REQUIRED|Keep the step from Resolved to Closed.', 1;
        IF EXISTS (SELECT 1 FROM @Flow) AND NOT EXISTS (SELECT 1 FROM @Flow WHERE FromStatus = 'New')
            THROW 50607, 'NEW_STUCK|Add at least one step out of New.', 1;
    END;

    BEGIN TRANSACTION;
    DECLARE @Old NVARCHAR(MAX) = (SELECT
        (SELECT Priority AS priority, ResponseMinutes AS responseMinutes, ResolutionMinutes AS resolutionMinutes FROM Ticket.SlaPolicy WHERE TenantId = @TenantId FOR JSON PATH) AS sla,
        (SELECT FromStatus AS [from], ToStatus AS [to] FROM Ticket.WorkflowTransition WHERE TenantId = @TenantId FOR JSON PATH) AS workflow
        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);

    IF @SlaJson IS NOT NULL
        MERGE Ticket.SlaPolicy AS t
        USING @Sla AS s ON t.TenantId = @TenantId AND t.Priority = s.Priority
        WHEN MATCHED THEN UPDATE SET ResponseMinutes = s.ResponseMinutes, ResolutionMinutes = s.ResolutionMinutes, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
        WHEN NOT MATCHED THEN INSERT (TenantId, Priority, ResponseMinutes, ResolutionMinutes, ModifiedBy) VALUES (@TenantId, s.Priority, s.ResponseMinutes, s.ResolutionMinutes, @UserId);

    IF @TransitionsJson IS NOT NULL
    BEGIN
        DELETE FROM Ticket.WorkflowTransition WHERE TenantId = @TenantId;
        INSERT INTO Ticket.WorkflowTransition (TenantId, FromStatus, ToStatus) SELECT @TenantId, FromStatus, ToStatus FROM @Flow;
    END;

    DECLARE @New NVARCHAR(MAX) = (SELECT
        (SELECT Priority AS priority, ResponseMinutes AS responseMinutes, ResolutionMinutes AS resolutionMinutes FROM Ticket.SlaPolicy WHERE TenantId = @TenantId FOR JSON PATH) AS sla,
        (SELECT FromStatus AS [from], ToStatus AS [to] FROM Ticket.WorkflowTransition WHERE TenantId = @TenantId FOR JSON PATH) AS workflow
        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Ticket', @EntityType = N'Settings', @EntityId = N'Ticket', @Action = 'Update',
         @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
END;
GO
