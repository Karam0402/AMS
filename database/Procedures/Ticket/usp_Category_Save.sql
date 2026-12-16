/* Creates or updates a ticket category by code. Returns Created. */
CREATE OR ALTER PROCEDURE Ticket.usp_Category_Save
    @Code                     NVARCHAR(50),
    @Name                     NVARCHAR(200),
    @DefaultPriority          VARCHAR(10) = 'Medium',
    @DefaultAssigneeUserName  NVARCHAR(100) = NULL,
    @EscalationUserName       NVARCHAR(100) = NULL,
    @Description              NVARCHAR(500) = NULL,
    @IsActive                 BIT = 1,
    @ExpectedRowVer           BINARY(8) = NULL,
    @TenantId                 INT,
    @UserId                   BIGINT,
    @CorrelationId            VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @DefaultPriority NOT IN ('Critical', 'High', 'Medium', 'Low')
        THROW 50601, 'INVALID_PRIORITY|Priority must be Critical, High, Medium or Low.', 1;
    DECLARE @AssigneeId BIGINT = NULL, @EscalationId BIGINT = NULL;
    IF @DefaultAssigneeUserName IS NOT NULL
    BEGIN
        SET @AssigneeId = (SELECT UserId FROM Security.UserAccount WHERE TenantId = @TenantId AND NormalizedUserName = UPPER(@DefaultAssigneeUserName) AND IsActive = 1);
        IF @AssigneeId IS NULL THROW 50602, 'UNKNOWN_USER|The default assignee does not exist or is inactive.', 1;
    END;
    IF @EscalationUserName IS NOT NULL
    BEGIN
        SET @EscalationId = (SELECT UserId FROM Security.UserAccount WHERE TenantId = @TenantId AND NormalizedUserName = UPPER(@EscalationUserName) AND IsActive = 1);
        IF @EscalationId IS NULL THROW 50602, 'UNKNOWN_USER|The escalation contact does not exist or is inactive.', 1;
    END;

    BEGIN TRANSACTION;
    DECLARE @Id INT, @RowVer BINARY(8), @Old NVARCHAR(MAX);
    SELECT @Id = CategoryId, @RowVer = RowVer,
           @Old = (SELECT Name AS name, DefaultPriority AS defaultPriority, DefaultAssigneeId AS defaultAssigneeId, EscalationUserId AS escalationUserId, IsActive AS isActive
                   FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES)
    FROM Ticket.Category WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND Code = @Code;
    IF @Id IS NOT NULL AND @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52601, 'CATEGORY_CHANGED|Someone else changed this category. Reload and try again.', 1;

    DECLARE @Created BIT = 0, @Action VARCHAR(20) = 'Update';
    IF @Id IS NULL
    BEGIN
        INSERT INTO Ticket.Category (TenantId, Code, Name, DefaultPriority, DefaultAssigneeId, EscalationUserId, Description, IsActive, CreatedBy)
        VALUES (@TenantId, @Code, @Name, @DefaultPriority, @AssigneeId, @EscalationId, @Description, @IsActive, @UserId);
        SET @Created = 1; SET @Action = 'Create'; SET @Old = NULL;
    END
    ELSE
        UPDATE Ticket.Category
        SET Name = @Name, DefaultPriority = @DefaultPriority, DefaultAssigneeId = @AssigneeId, EscalationUserId = @EscalationId,
            Description = @Description, IsActive = @IsActive, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
        WHERE CategoryId = @Id;

    DECLARE @New NVARCHAR(MAX) = (SELECT @Name AS name, @DefaultPriority AS defaultPriority, @AssigneeId AS defaultAssigneeId, @EscalationId AS escalationUserId, @IsActive AS isActive
                                  FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Ticket', @EntityType = N'Category', @EntityId = @Code, @Action = @Action,
         @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT @Created AS Created;
END;
GO
