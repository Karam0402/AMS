/*
  A step on a work order:
    Save     - checklist results, costs, downtime and notes (while not completed or cancelled)
    Assign   - change the technician and due date (managers)
    Start    - Open or OnHold -> InProgress
    Hold     - InProgress -> OnHold
    Complete - InProgress -> Completed; every checklist item must be done
    Cancel   - Open, InProgress or OnHold -> Cancelled (managers)
  A technician without @CanManage may act only on work orders assigned to them, and cannot Assign or Cancel.
  Returns the new status.
*/
CREATE OR ALTER PROCEDURE Maintenance.usp_WorkOrder_Act
    @WorkOrderNo       NVARCHAR(60),
    @Action            VARCHAR(10),
    @CanManage         BIT = 0,
    @AssignedUserName  NVARCHAR(100) = NULL,
    @DueDate           DATE = NULL,
    @ChecklistJson     NVARCHAR(MAX) = NULL,
    @LaborCost         DECIMAL(18,2) = NULL,
    @PartsCost         DECIMAL(18,2) = NULL,
    @OtherCost         DECIMAL(18,2) = NULL,
    @DowntimeMinutes   INT = NULL,
    @CompletionNotes   NVARCHAR(2000) = NULL,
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
    IF @Action NOT IN ('Save', 'Assign', 'Start', 'Hold', 'Complete', 'Cancel')
        THROW 50505, 'INVALID_ACTION|Action must be Save, Assign, Start, Hold, Complete or Cancel.', 1;
    IF @CanManage = 0 AND @Action IN ('Assign', 'Cancel')
        THROW 53501, 'MANAGER_ONLY|Only maintenance managers can assign or cancel work orders.', 1;
    IF @ChecklistJson IS NOT NULL AND (ISJSON(@ChecklistJson) = 0 OR LEFT(LTRIM(@ChecklistJson), 1) <> N'[')
        THROW 50502, 'INVALID_CHECKLIST|The checklist must be a list of items.', 1;
    IF ISNULL(@LaborCost, 0) < 0 OR ISNULL(@PartsCost, 0) < 0 OR ISNULL(@OtherCost, 0) < 0 OR ISNULL(@DowntimeMinutes, 0) < 0
        THROW 50506, 'NEGATIVE_VALUE|Costs and downtime cannot be negative.', 1;

    DECLARE @NewUserId BIGINT = NULL;
    IF @Action = 'Assign' AND @AssignedUserName IS NOT NULL
    BEGIN
        SET @NewUserId = (SELECT UserId FROM Security.UserAccount WHERE TenantId = @TenantId AND NormalizedUserName = UPPER(@AssignedUserName) AND IsActive = 1);
        IF @NewUserId IS NULL THROW 50503, 'UNKNOWN_USER|The technician does not exist or is inactive.', 1;
    END;

    BEGIN TRANSACTION;
    DECLARE @Id BIGINT, @RowVer BINARY(8), @Status VARCHAR(12), @Assignee BIGINT, @Checklist NVARCHAR(MAX), @Due DATE, @Started DATETIME2(3);
    SELECT @Id = WorkOrderId, @RowVer = RowVer, @Status = Status, @Assignee = AssignedUserId, @Checklist = ChecklistJson, @Due = DueDate, @Started = StartedAt
    FROM Maintenance.WorkOrder WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND WorkOrderNo = @WorkOrderNo;
    IF @Id IS NULL THROW 51503, 'WORK_ORDER_NOT_FOUND|The work order does not exist.', 1;
    IF @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52504, 'WORK_ORDER_CHANGED|Someone else changed this work order. Reload and try again.', 1;
    IF @CanManage = 0 AND (@Assignee IS NULL OR @Assignee <> @UserId)
        THROW 53502, 'NOT_ASSIGNED|This work order is not assigned to you.', 1;
    IF @Status IN ('Completed', 'Cancelled')
        THROW 52505, 'WORK_ORDER_CLOSED|A completed or cancelled work order cannot be changed.', 1;

    -- Checklist results keep the plan's items: only done and note may change, matched by position.
    DECLARE @Merged NVARCHAR(MAX) = @Checklist;
    IF @ChecklistJson IS NOT NULL
    BEGIN
        IF @Checklist IS NULL
            SET @Merged = (SELECT LEFT(JSON_VALUE(j.[value], '$.item'), 300) AS item, CAST(ISNULL(TRY_CAST(JSON_VALUE(j.[value], '$.done') AS BIT), 0) AS BIT) AS done,
                                  LEFT(JSON_VALUE(j.[value], '$.note'), 500) AS note
                           FROM OPENJSON(@ChecklistJson) j WHERE JSON_VALUE(j.[value], '$.item') IS NOT NULL
                           ORDER BY CAST(j.[key] AS INT) FOR JSON PATH, INCLUDE_NULL_VALUES);
        ELSE
            SET @Merged = (SELECT JSON_VALUE(o.[value], '$.item') AS item,
                                  CAST(COALESCE(TRY_CAST(JSON_VALUE(n.[value], '$.done') AS BIT), TRY_CAST(JSON_VALUE(o.[value], '$.done') AS BIT), 0) AS BIT) AS done,
                                  LEFT(COALESCE(JSON_VALUE(n.[value], '$.note'), JSON_VALUE(o.[value], '$.note')), 500) AS note
                           FROM OPENJSON(@Checklist) o
                           LEFT JOIN OPENJSON(@ChecklistJson) n ON n.[key] = o.[key]
                           ORDER BY CAST(o.[key] AS INT) FOR JSON PATH, INCLUDE_NULL_VALUES);
    END;

    DECLARE @NewStatus VARCHAR(12) = @Status;
    IF @Action = 'Start'
    BEGIN
        IF @Status NOT IN ('Open', 'OnHold') THROW 52506, 'INVALID_TRANSITION|Only an open or on-hold work order can be started.', 1;
        SET @NewStatus = 'InProgress';
    END
    ELSE IF @Action = 'Hold'
    BEGIN
        IF @Status <> 'InProgress' THROW 52506, 'INVALID_TRANSITION|Only a work order in progress can be put on hold.', 1;
        SET @NewStatus = 'OnHold';
    END
    ELSE IF @Action = 'Complete'
    BEGIN
        IF @Status <> 'InProgress' THROW 52506, 'INVALID_TRANSITION|Start the work order before completing it.', 1;
        IF @Merged IS NOT NULL AND EXISTS (SELECT 1 FROM OPENJSON(@Merged) j WHERE ISNULL(TRY_CAST(JSON_VALUE(j.[value], '$.done') AS BIT), 0) = 0)
            THROW 52507, 'CHECKLIST_INCOMPLETE|Tick every checklist item before completing the work order.', 1;
        SET @NewStatus = 'Completed';
    END
    ELSE IF @Action = 'Cancel'
        SET @NewStatus = 'Cancelled';

    UPDATE Maintenance.WorkOrder
    SET Status = @NewStatus,
        AssignedUserId = CASE WHEN @Action = 'Assign' THEN @NewUserId ELSE AssignedUserId END,
        DueDate = CASE WHEN @Action = 'Assign' AND @DueDate IS NOT NULL THEN @DueDate ELSE DueDate END,
        StartedAt = CASE WHEN @Action = 'Start' AND StartedAt IS NULL THEN SYSUTCDATETIME() ELSE StartedAt END,
        CompletedAt = CASE WHEN @NewStatus IN ('Completed', 'Cancelled') THEN SYSUTCDATETIME() ELSE CompletedAt END,
        ChecklistJson = @Merged,
        LaborCost = CASE WHEN @Action IN ('Save', 'Complete', 'Hold') THEN @LaborCost ELSE LaborCost END,
        PartsCost = CASE WHEN @Action IN ('Save', 'Complete', 'Hold') THEN @PartsCost ELSE PartsCost END,
        OtherCost = CASE WHEN @Action IN ('Save', 'Complete', 'Hold') THEN @OtherCost ELSE OtherCost END,
        DowntimeMinutes = CASE WHEN @Action IN ('Save', 'Complete', 'Hold') THEN @DowntimeMinutes ELSE DowntimeMinutes END,
        CompletionNotes = CASE WHEN @Action IN ('Save', 'Complete', 'Hold', 'Cancel') THEN ISNULL(@CompletionNotes, CompletionNotes) ELSE CompletionNotes END,
        ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
    WHERE WorkOrderId = @Id;

    DECLARE @Old NVARCHAR(MAX) = (SELECT @Status AS status, @Assignee AS assignedUserId, @Due AS dueDate FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    DECLARE @New NVARCHAR(MAX) = (SELECT w.Status AS status, w.AssignedUserId AS assignedUserId, w.DueDate AS dueDate, w.LaborCost AS laborCost,
                                         w.PartsCost AS partsCost, w.OtherCost AS otherCost, w.DowntimeMinutes AS downtimeMinutes
                                  FROM Maintenance.WorkOrder w WHERE w.WorkOrderId = @Id FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    DECLARE @AuditAction VARCHAR(20) = CASE WHEN @NewStatus <> @Status THEN 'StatusChange' ELSE 'Update' END;
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Maintenance', @EntityType = N'WorkOrder', @EntityId = @WorkOrderNo, @Action = @AuditAction,
         @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT @NewStatus AS Status;
END;
GO
