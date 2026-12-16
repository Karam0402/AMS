/*
  Turns due plans into preventive work orders. A plan is due when its next due date minus its lead days has arrived.
  If several occurrences were missed (the plan was inactive or the job did not run), only the latest is created and the
  older ones are skipped. With @PlanCode, creates the next work order of that plan now, whatever its lead days.
  Returns the created work order numbers.
*/
CREATE OR ALTER PROCEDURE Maintenance.usp_Plan_GenerateDue
    @PlanCode       NVARCHAR(50) = NULL,
    @Today          DATE = NULL,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    SET @Today = ISNULL(@Today, CAST(SYSUTCDATETIME() AS DATE));

    IF @PlanCode IS NOT NULL
    BEGIN
        DECLARE @Check INT, @CheckActive BIT;
        SELECT @Check = PlanId, @CheckActive = IsActive FROM Maintenance.[Plan] WHERE TenantId = @TenantId AND Code = @PlanCode;
        IF @Check IS NULL THROW 51502, 'PLAN_NOT_FOUND|The maintenance plan does not exist.', 1;
        IF @CheckActive = 0 THROW 52503, 'PLAN_INACTIVE|Activate the plan before creating work orders from it.', 1;
    END;

    DECLARE @Created TABLE (WorkOrderNo NVARCHAR(60));
    DECLARE @PlanId INT, @Code NVARCHAR(50), @Name NVARCHAR(200), @AssetId BIGINT, @Freq VARCHAR(10), @Interval SMALLINT, @Start DATE,
            @N INT, @Lead SMALLINT, @Priority VARCHAR(10), @Assignee BIGINT, @Instructions NVARCHAR(2000), @Checklist NVARCHAR(MAX);

    DECLARE plans CURSOR LOCAL FAST_FORWARD FOR
        SELECT p.PlanId, p.Code, p.Name, p.AssetId, p.Frequency, p.IntervalCount, p.StartDate, p.NextOccurrence, p.LeadDays, p.Priority,
               p.AssignedUserId, p.Instructions, p.ChecklistJson
        FROM Maintenance.[Plan] p
        INNER JOIN Asset.vw_AssetRef a ON a.AssetId = p.AssetId AND a.TenantId = @TenantId
        WHERE p.TenantId = @TenantId AND p.IsActive = 1 AND a.Status <> 'Disposed'
          AND (@PlanCode IS NULL AND DATEADD(DAY, -p.LeadDays, p.NextDueDate) <= @Today OR p.Code = @PlanCode);
    OPEN plans;
    FETCH NEXT FROM plans INTO @PlanId, @Code, @Name, @AssetId, @Freq, @Interval, @Start, @N, @Lead, @Priority, @Assignee, @Instructions, @Checklist;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        IF @PlanCode IS NULL
            WHILE DATEADD(DAY, -@Lead, Maintenance.fn_Occurrence(@Start, @Freq, @Interval, @N + 1)) <= @Today
                SET @N += 1;
        DECLARE @Due DATE = Maintenance.fn_Occurrence(@Start, @Freq, @Interval, @N);

        BEGIN TRANSACTION;
        IF NOT EXISTS (SELECT 1 FROM Maintenance.WorkOrder WHERE TenantId = @TenantId AND PlanId = @PlanId AND DueDate = @Due)
        BEGIN
            DECLARE @No NVARCHAR(60);
            EXEC Maintenance.usp_WorkOrder_NewNumber @WorkOrderNo = @No OUTPUT, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
            DECLARE @Items NVARCHAR(MAX) = CASE WHEN @Checklist IS NULL THEN NULL ELSE
                (SELECT j.[value] AS item, CAST(0 AS BIT) AS done, CAST(NULL AS NVARCHAR(500)) AS note
                 FROM OPENJSON(@Checklist) j WHERE j.[type] = 1 ORDER BY CAST(j.[key] AS INT) FOR JSON PATH, INCLUDE_NULL_VALUES) END;
            INSERT INTO Maintenance.WorkOrder (TenantId, WorkOrderNo, WorkType, PlanId, AssetId, Title, Description, Priority, Status, DueDate, AssignedUserId, ChecklistJson, CreatedBy)
            VALUES (@TenantId, @No, 'Preventive', @PlanId, @AssetId, LEFT(@Name, 200), @Instructions, @Priority, 'Open', @Due, @Assignee, @Items, @UserId);
            INSERT INTO @Created VALUES (@No);
            DECLARE @New NVARCHAR(MAX) = (SELECT @Code AS planCode, @Due AS dueDate, @Assignee AS assignedUserId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
            EXEC Logging.usp_BusinessAudit_Insert @Module = N'Maintenance', @EntityType = N'WorkOrder', @EntityId = @No, @Action = 'Create',
                 @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
        END;
        UPDATE Maintenance.[Plan]
        SET NextOccurrence = @N + 1, NextDueDate = Maintenance.fn_Occurrence(@Start, @Freq, @Interval, @N + 1), LastGeneratedAt = SYSUTCDATETIME()
        WHERE PlanId = @PlanId;
        COMMIT;

        FETCH NEXT FROM plans INTO @PlanId, @Code, @Name, @AssetId, @Freq, @Interval, @Start, @N, @Lead, @Priority, @Assignee, @Instructions, @Checklist;
    END;
    CLOSE plans;
    DEALLOCATE plans;

    SELECT WorkOrderNo FROM @Created ORDER BY WorkOrderNo;
END;
GO
