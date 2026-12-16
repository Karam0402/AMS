/* Creates a corrective work order for an asset, optionally from a ticket (the ticket's asset is used when none is given). Returns WorkOrderNo. */
CREATE OR ALTER PROCEDURE Maintenance.usp_WorkOrder_Create
    @AssetTag          NVARCHAR(60) = NULL,
    @TicketNo          NVARCHAR(60) = NULL,
    @Title             NVARCHAR(200),
    @Description       NVARCHAR(2000) = NULL,
    @Priority          VARCHAR(10) = 'Medium',
    @DueDate           DATE = NULL,
    @AssignedUserName  NVARCHAR(100) = NULL,
    @TenantId          INT,
    @UserId            BIGINT,
    @CorrelationId     VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @TicketId BIGINT = NULL, @TicketAssetId BIGINT = NULL;
    IF @TicketNo IS NOT NULL
    BEGIN
        SELECT @TicketId = TicketId, @TicketAssetId = AssetId FROM Ticket.Ticket WHERE TenantId = @TenantId AND TicketNo = @TicketNo;
        IF @TicketId IS NULL THROW 51601, 'TICKET_NOT_FOUND|The ticket does not exist.', 1;
    END;

    DECLARE @AssetId BIGINT, @AssetStatus VARCHAR(20);
    IF @AssetTag IS NOT NULL
        SELECT @AssetId = AssetId, @AssetStatus = Status FROM Asset.vw_AssetRef WHERE TenantId = @TenantId AND AssetTag = @AssetTag;
    ELSE IF @TicketAssetId IS NOT NULL
        SELECT @AssetId = AssetId, @AssetStatus = Status FROM Asset.vw_AssetRef WHERE TenantId = @TenantId AND AssetId = @TicketAssetId;
    IF @AssetId IS NULL
    BEGIN
        IF @AssetTag IS NULL THROW 50504, 'ASSET_REQUIRED|Choose the asset to work on.', 1;
        THROW 51501, 'ASSET_NOT_FOUND|The asset does not exist.', 1;
    END;
    IF @AssetStatus = 'Disposed' THROW 52501, 'ASSET_DISPOSED|A disposed asset cannot have new work orders.', 1;

    DECLARE @AssignedUserId BIGINT = NULL;
    IF @AssignedUserName IS NOT NULL
    BEGIN
        SET @AssignedUserId = (SELECT UserId FROM Security.UserAccount WHERE TenantId = @TenantId AND NormalizedUserName = UPPER(@AssignedUserName) AND IsActive = 1);
        IF @AssignedUserId IS NULL THROW 50503, 'UNKNOWN_USER|The technician does not exist or is inactive.', 1;
    END;

    BEGIN TRANSACTION;
    DECLARE @No NVARCHAR(60);
    EXEC Maintenance.usp_WorkOrder_NewNumber @WorkOrderNo = @No OUTPUT, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    INSERT INTO Maintenance.WorkOrder (TenantId, WorkOrderNo, WorkType, AssetId, TicketId, Title, Description, Priority, Status, DueDate, AssignedUserId, CreatedBy)
    VALUES (@TenantId, @No, 'Corrective', @AssetId, @TicketId, @Title, @Description, @Priority, 'Open', ISNULL(@DueDate, CAST(SYSUTCDATETIME() AS DATE)), @AssignedUserId, @UserId);

    IF @TicketId IS NOT NULL
        INSERT INTO Ticket.TicketEvent (TenantId, TicketId, EventType, Remarks, CreatedBy)
        VALUES (@TenantId, @TicketId, 'WorkOrderCreated', @No, @UserId);

    DECLARE @New NVARCHAR(MAX) = (SELECT @Title AS title, @AssetTag AS assetTag, @TicketNo AS ticketNo, @Priority AS priority, @AssignedUserId AS assignedUserId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Maintenance', @EntityType = N'WorkOrder', @EntityId = @No, @Action = 'Create',
         @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT @No AS WorkOrderNo;
END;
GO
