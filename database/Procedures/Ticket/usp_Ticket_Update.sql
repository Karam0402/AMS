/* Changes a ticket's details. A priority change recalculates the SLA due times from when the ticket was raised. */
CREATE OR ALTER PROCEDURE Ticket.usp_Ticket_Update
    @TicketNo        NVARCHAR(60),
    @Title           NVARCHAR(200),
    @Description     NVARCHAR(4000) = NULL,
    @CategoryCode    NVARCHAR(50),
    @Priority        VARCHAR(10),
    @Severity        VARCHAR(2),
    @AssetTag        NVARCHAR(60) = NULL,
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
    IF @Priority NOT IN ('Critical', 'High', 'Medium', 'Low') THROW 50601, 'INVALID_PRIORITY|Priority must be Critical, High, Medium or Low.', 1;
    IF @Severity NOT IN ('S1', 'S2', 'S3', 'S4') THROW 50609, 'INVALID_SEVERITY|Severity must be S1, S2, S3 or S4.', 1;
    DECLARE @CategoryId INT = (SELECT CategoryId FROM Ticket.Category WHERE TenantId = @TenantId AND Code = @CategoryCode);
    IF @CategoryId IS NULL THROW 50608, 'UNKNOWN_CATEGORY|Choose a ticket category.', 1;
    DECLARE @AssetId BIGINT = NULL;
    IF @AssetTag IS NOT NULL
    BEGIN
        SET @AssetId = (SELECT AssetId FROM Asset.vw_AssetRef WHERE TenantId = @TenantId AND AssetTag = @AssetTag);
        IF @AssetId IS NULL THROW 50610, 'UNKNOWN_ASSET|The asset does not exist.', 1;
    END;

    BEGIN TRANSACTION;
    DECLARE @Id BIGINT, @RowVer BINARY(8), @Status VARCHAR(12), @OldPriority VARCHAR(10), @Created DATETIME2(3), @HeldMinutes INT, @Old NVARCHAR(MAX);
    SELECT @Id = TicketId, @RowVer = RowVer, @Status = Status, @OldPriority = Priority, @Created = CreatedAt, @HeldMinutes = OnHoldMinutes,
           @Old = (SELECT Title AS title, CategoryId AS categoryId, Priority AS priority, Severity AS severity, AssetId AS assetId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES)
    FROM Ticket.Ticket WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND TicketNo = @TicketNo;
    IF @Id IS NULL THROW 51601, 'TICKET_NOT_FOUND|The ticket does not exist.', 1;
    IF @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52602, 'TICKET_CHANGED|Someone else changed this ticket. Reload and try again.', 1;
    IF @Status = 'Closed' THROW 52605, 'TICKET_CLOSED|Reopen the ticket before changing it.', 1;

    DECLARE @Response INT, @Resolution INT;
    SELECT @Response = ISNULL(s.ResponseMinutes, d.ResponseMinutes), @Resolution = ISNULL(s.ResolutionMinutes, d.ResolutionMinutes)
    FROM Ticket.fn_SlaDefaults() d LEFT JOIN Ticket.SlaPolicy s ON s.TenantId = @TenantId AND s.Priority = d.Priority WHERE d.Priority = @Priority;

    UPDATE Ticket.Ticket
    SET Title = @Title, Description = @Description, CategoryId = @CategoryId, Priority = @Priority, Severity = @Severity, AssetId = @AssetId,
        ResponseDueAt = CASE WHEN @Priority <> @OldPriority THEN Ticket.fn_SlaAddMinutes(@TenantId, @Created, @Response + @HeldMinutes) ELSE ResponseDueAt END,
        ResolutionDueAt = CASE WHEN @Priority <> @OldPriority AND ReopenCount = 0 THEN Ticket.fn_SlaAddMinutes(@TenantId, @Created, @Resolution + @HeldMinutes) ELSE ResolutionDueAt END,
        ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
    WHERE TicketId = @Id;
    INSERT INTO Ticket.TicketEvent (TenantId, TicketId, EventType, Remarks, CreatedBy)
    VALUES (@TenantId, @Id, 'Updated', CASE WHEN @Priority <> @OldPriority THEN N'Priority ' + @OldPriority + N' → ' + @Priority END, @UserId);

    DECLARE @New NVARCHAR(MAX) = (SELECT @Title AS title, @CategoryId AS categoryId, @Priority AS priority, @Severity AS severity, @AssetId AS assetId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Ticket', @EntityType = N'Ticket', @EntityId = @TicketNo, @Action = 'Update',
         @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
END;
GO
