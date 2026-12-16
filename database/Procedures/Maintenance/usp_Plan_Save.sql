/*
  Creates or updates a plan by code. A new plan's first due date is its start date. Changing the start date, frequency
  or interval restarts the schedule from the first occurrence on or after today. Returns Created.
*/
CREATE OR ALTER PROCEDURE Maintenance.usp_Plan_Save
    @Code              NVARCHAR(50),
    @Name              NVARCHAR(200),
    @AssetTag          NVARCHAR(60),
    @Frequency         VARCHAR(10),
    @IntervalCount     SMALLINT = 1,
    @StartDate         DATE,
    @LeadDays          SMALLINT = 0,
    @Priority          VARCHAR(10) = 'Medium',
    @AssignedUserName  NVARCHAR(100) = NULL,
    @EstimatedMinutes  INT = NULL,
    @EstimatedCost     DECIMAL(18,2) = NULL,
    @Instructions      NVARCHAR(2000) = NULL,
    @ChecklistJson     NVARCHAR(MAX) = NULL,
    @IsActive          BIT = 1,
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
    IF @Frequency NOT IN ('Daily', 'Weekly', 'Monthly', 'Quarterly', 'Yearly')
        THROW 50501, 'INVALID_FREQUENCY|Frequency must be Daily, Weekly, Monthly, Quarterly or Yearly.', 1;
    IF @ChecklistJson IS NOT NULL AND (ISJSON(@ChecklistJson) = 0 OR LEFT(LTRIM(@ChecklistJson), 1) <> N'[')
        THROW 50502, 'INVALID_CHECKLIST|The checklist must be a list of items.', 1;

    DECLARE @AssetId BIGINT, @AssetStatus VARCHAR(20);
    SELECT @AssetId = AssetId, @AssetStatus = Status FROM Asset.vw_AssetRef WHERE TenantId = @TenantId AND AssetTag = @AssetTag;
    IF @AssetId IS NULL THROW 51501, 'ASSET_NOT_FOUND|The asset does not exist.', 1;
    IF @AssetStatus = 'Disposed' AND @IsActive = 1 THROW 52501, 'ASSET_DISPOSED|A disposed asset cannot have an active maintenance plan.', 1;

    DECLARE @AssignedUserId BIGINT = NULL;
    IF @AssignedUserName IS NOT NULL
    BEGIN
        SET @AssignedUserId = (SELECT UserId FROM Security.UserAccount WHERE TenantId = @TenantId AND NormalizedUserName = UPPER(@AssignedUserName) AND IsActive = 1);
        IF @AssignedUserId IS NULL THROW 50503, 'UNKNOWN_USER|The technician does not exist or is inactive.', 1;
    END;

    DECLARE @Today DATE = CAST(SYSUTCDATETIME() AS DATE);
    BEGIN TRANSACTION;
    DECLARE @Id INT, @RowVer BINARY(8), @OldStart DATE, @OldFreq VARCHAR(10), @OldInterval SMALLINT, @Old NVARCHAR(MAX);
    SELECT @Id = PlanId, @RowVer = RowVer, @OldStart = StartDate, @OldFreq = Frequency, @OldInterval = IntervalCount,
           @Old = (SELECT Name AS name, Frequency AS frequency, IntervalCount AS intervalCount, StartDate AS startDate, LeadDays AS leadDays,
                          Priority AS priority, AssignedUserId AS assignedUserId, IsActive AS isActive FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES)
    FROM Maintenance.[Plan] WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND Code = @Code;
    IF @Id IS NOT NULL AND @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52502, 'PLAN_CHANGED|Someone else changed this plan. Reload and try again.', 1;

    -- The first occurrence on or after the later of the start date and today.
    DECLARE @N INT = 0;
    IF @Id IS NULL OR @OldStart <> @StartDate OR @OldFreq <> @Frequency OR @OldInterval <> @IntervalCount
    BEGIN
        IF @StartDate < @Today
            SET @N = CASE @Frequency
                WHEN 'Daily' THEN DATEDIFF(DAY, @StartDate, @Today) / @IntervalCount
                WHEN 'Weekly' THEN DATEDIFF(DAY, @StartDate, @Today) / (7 * @IntervalCount)
                WHEN 'Monthly' THEN DATEDIFF(MONTH, @StartDate, @Today) / @IntervalCount
                WHEN 'Quarterly' THEN DATEDIFF(MONTH, @StartDate, @Today) / (3 * @IntervalCount)
                ELSE DATEDIFF(YEAR, @StartDate, @Today) / @IntervalCount END - 1;
        IF @N < 0 SET @N = 0;
        WHILE Maintenance.fn_Occurrence(@StartDate, @Frequency, @IntervalCount, @N) < @Today
            SET @N += 1;
    END
    ELSE
        SET @N = NULL;

    DECLARE @Created BIT = 0, @Action VARCHAR(20) = 'Update';
    IF @Id IS NULL
    BEGIN
        INSERT INTO Maintenance.[Plan] (TenantId, Code, Name, AssetId, Frequency, IntervalCount, StartDate, NextDueDate, NextOccurrence, LeadDays, Priority,
                                        AssignedUserId, EstimatedMinutes, EstimatedCost, Instructions, ChecklistJson, IsActive, CreatedBy)
        VALUES (@TenantId, @Code, @Name, @AssetId, @Frequency, @IntervalCount, @StartDate, Maintenance.fn_Occurrence(@StartDate, @Frequency, @IntervalCount, @N), @N,
                @LeadDays, @Priority, @AssignedUserId, @EstimatedMinutes, @EstimatedCost, @Instructions, @ChecklistJson, @IsActive, @UserId);
        SET @Created = 1; SET @Action = 'Create'; SET @Old = NULL;
    END
    ELSE
        UPDATE Maintenance.[Plan]
        SET Name = @Name, AssetId = @AssetId, Frequency = @Frequency, IntervalCount = @IntervalCount, StartDate = @StartDate,
            NextOccurrence = ISNULL(@N, NextOccurrence),
            NextDueDate = CASE WHEN @N IS NULL THEN NextDueDate ELSE Maintenance.fn_Occurrence(@StartDate, @Frequency, @IntervalCount, @N) END,
            LeadDays = @LeadDays, Priority = @Priority, AssignedUserId = @AssignedUserId, EstimatedMinutes = @EstimatedMinutes,
            EstimatedCost = @EstimatedCost, Instructions = @Instructions, ChecklistJson = @ChecklistJson, IsActive = @IsActive,
            ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
        WHERE PlanId = @Id;

    DECLARE @New NVARCHAR(MAX) = (SELECT @Name AS name, @Frequency AS frequency, @IntervalCount AS intervalCount, @StartDate AS startDate, @LeadDays AS leadDays,
                                         @Priority AS priority, @AssignedUserId AS assignedUserId, @IsActive AS isActive FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Maintenance', @EntityType = N'Plan', @EntityId = @Code, @Action = @Action,
         @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT @Created AS Created;
END;
GO
