/*
  Raises a ticket. Priority defaults to the category's; the category's default assignee is used when none is given
  (the ticket then starts Assigned). SLA due times come from the tenant's targets for the priority, counted on its SLA clock (24 x 7 or working time). Returns TicketNo.
  @ReportedByUserName lets an agent raise a ticket on someone's behalf; the service passes it only for agents.
*/
CREATE OR ALTER PROCEDURE Ticket.usp_Ticket_Create
    @Title               NVARCHAR(200),
    @Description         NVARCHAR(4000) = NULL,
    @CategoryCode        NVARCHAR(50),
    @Priority            VARCHAR(10) = NULL,
    @Severity            VARCHAR(2) = 'S3',
    @AssetTag            NVARCHAR(60) = NULL,
    @ReportedByUserName  NVARCHAR(100) = NULL,
    @AssignedUserName    NVARCHAR(100) = NULL,
    @TenantId            INT,
    @UserId              BIGINT,
    @CorrelationId       VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @CategoryId INT, @DefaultPriority VARCHAR(10), @DefaultAssignee BIGINT;
    SELECT @CategoryId = CategoryId, @DefaultPriority = DefaultPriority, @DefaultAssignee = DefaultAssigneeId
    FROM Ticket.Category WHERE TenantId = @TenantId AND Code = @CategoryCode AND IsActive = 1;
    IF @CategoryId IS NULL THROW 50608, 'UNKNOWN_CATEGORY|Choose an active ticket category.', 1;
    SET @Priority = ISNULL(@Priority, @DefaultPriority);
    IF @Priority NOT IN ('Critical', 'High', 'Medium', 'Low') THROW 50601, 'INVALID_PRIORITY|Priority must be Critical, High, Medium or Low.', 1;
    IF @Severity NOT IN ('S1', 'S2', 'S3', 'S4') THROW 50609, 'INVALID_SEVERITY|Severity must be S1, S2, S3 or S4.', 1;

    DECLARE @AssetId BIGINT = NULL;
    IF @AssetTag IS NOT NULL
    BEGIN
        SET @AssetId = (SELECT AssetId FROM Asset.vw_AssetRef WHERE TenantId = @TenantId AND AssetTag = @AssetTag);
        IF @AssetId IS NULL THROW 50610, 'UNKNOWN_ASSET|The asset does not exist.', 1;
    END;

    DECLARE @ReporterId BIGINT = @UserId;
    IF @ReportedByUserName IS NOT NULL
    BEGIN
        SET @ReporterId = (SELECT UserId FROM Security.UserAccount WHERE TenantId = @TenantId AND NormalizedUserName = UPPER(@ReportedByUserName) AND IsActive = 1);
        IF @ReporterId IS NULL THROW 50602, 'UNKNOWN_USER|The reporter does not exist or is inactive.', 1;
    END;
    DECLARE @AssigneeId BIGINT = @DefaultAssignee;
    IF @AssignedUserName IS NOT NULL
    BEGIN
        SET @AssigneeId = (SELECT UserId FROM Security.UserAccount WHERE TenantId = @TenantId AND NormalizedUserName = UPPER(@AssignedUserName) AND IsActive = 1);
        IF @AssigneeId IS NULL THROW 50602, 'UNKNOWN_USER|The assignee does not exist or is inactive.', 1;
    END;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME(), @Response INT, @Resolution INT;
    SELECT @Response = ISNULL(s.ResponseMinutes, d.ResponseMinutes), @Resolution = ISNULL(s.ResolutionMinutes, d.ResolutionMinutes)
    FROM Ticket.fn_SlaDefaults() d LEFT JOIN Ticket.SlaPolicy s ON s.TenantId = @TenantId AND s.Priority = d.Priority
    WHERE d.Priority = @Priority;

    BEGIN TRANSACTION;
    IF NOT EXISTS (SELECT 1 FROM Core.NumberSequence WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND SequenceKey = N'TICKET')
        INSERT INTO Core.NumberSequence (TenantId, SequenceKey, Pattern, Padding) VALUES (@TenantId, N'TICKET', N'TKT-{YYYY}-{N}', 5);
    DECLARE @Number TABLE (FormattedNumber NVARCHAR(100), SequenceValue BIGINT);
    INSERT INTO @Number EXEC Core.usp_NumberSequence_Next @SequenceKey = N'TICKET', @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    DECLARE @No NVARCHAR(60) = (SELECT TOP (1) LEFT(FormattedNumber, 60) FROM @Number);

    DECLARE @Status VARCHAR(12) = CASE WHEN @AssigneeId IS NULL THEN 'New' ELSE 'Assigned' END;
    INSERT INTO Ticket.Ticket (TenantId, TicketNo, Title, Description, CategoryId, Priority, Severity, Status, AssetId, ReportedByUserId, AssignedUserId,
                               ResponseDueAt, ResolutionDueAt, CreatedBy, CreatedAt)
    VALUES (@TenantId, @No, @Title, @Description, @CategoryId, @Priority, @Severity, @Status, @AssetId, @ReporterId, @AssigneeId,
            Ticket.fn_SlaAddMinutes(@TenantId, @Now, @Response), Ticket.fn_SlaAddMinutes(@TenantId, @Now, @Resolution), @UserId, @Now);
    DECLARE @TicketId BIGINT = SCOPE_IDENTITY();
    INSERT INTO Ticket.TicketEvent (TenantId, TicketId, EventType, ToStatus, ToUserId, CreatedBy, CreatedAt)
    VALUES (@TenantId, @TicketId, 'Created', @Status, @AssigneeId, @UserId, @Now);

    DECLARE @New NVARCHAR(MAX) = (SELECT @Title AS title, @CategoryCode AS categoryCode, @Priority AS priority, @Severity AS severity, @AssetTag AS assetTag,
                                         @ReporterId AS reportedByUserId, @AssigneeId AS assignedUserId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Ticket', @EntityType = N'Ticket', @EntityId = @No, @Action = 'Create',
         @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT @No AS TicketNo;
END;
GO
