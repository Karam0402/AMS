/*
  Saves SLA targets (@SlaJson: [{"priority":"High","responseMinutes":60,"resolutionMinutes":480}, ...]) and the workflow
  (@TransitionsJson: [{"from":"New","to":"Assigned"}, ...]; NULL keeps it, "[]" restores the built-in workflow).
  Fixed rules: nothing returns to New, Closed is reached only from Resolved, and Resolved -> Closed must exist.
  @CalendarJson (NULL keeps it): {"mode":"Working","days":[{"day":1,"isWorking":true,"start":"09:30","end":"18:30"}, ... 7 days],
  "holidays":[{"date":"2027-01-26","name":"Republic Day"}]}. Day 1 is Monday. New times apply from now on.
*/
CREATE OR ALTER PROCEDURE Ticket.usp_Settings_Save
    @SlaJson          NVARCHAR(MAX) = NULL,
    @TransitionsJson  NVARCHAR(MAX) = NULL,
    @CalendarJson     NVARCHAR(MAX) = NULL,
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

    DECLARE @Mode VARCHAR(8);
    DECLARE @Days TABLE ([Day] INT PRIMARY KEY, IsWorking BIT, StartTime TIME(0), EndTime TIME(0));
    DECLARE @Holidays TABLE (HolidayDate DATE PRIMARY KEY, Name NVARCHAR(100));
    IF @CalendarJson IS NOT NULL
    BEGIN
        IF ISJSON(@CalendarJson) = 0 THROW 50612, 'INVALID_CALENDAR|The working time is not valid.', 1;
        SET @Mode = JSON_VALUE(@CalendarJson, '$.mode');
        IF @Mode IS NULL OR @Mode NOT IN ('24x7', 'Working') THROW 50612, 'INVALID_CALENDAR|Choose 24 x 7 or working days and hours.', 1;
        BEGIN TRY
            INSERT INTO @Days
            SELECT j.[day], ISNULL(j.isWorking, 0), TRY_CAST(j.start AS TIME(0)), TRY_CAST(j.[end] AS TIME(0))
            FROM OPENJSON(@CalendarJson, '$.days') WITH ([day] INT, isWorking BIT, start VARCHAR(8), [end] VARCHAR(8)) j;
            INSERT INTO @Holidays
            SELECT TRY_CAST(j.[date] AS DATE), LTRIM(RTRIM(j.name))
            FROM OPENJSON(@CalendarJson, '$.holidays') WITH ([date] VARCHAR(10), name NVARCHAR(200)) j;
        END TRY
        BEGIN CATCH
            THROW 50612, 'INVALID_CALENDAR|Each day and each holiday can be given once.', 1;
        END CATCH;
        IF (SELECT COUNT(*) FROM @Days WHERE [Day] BETWEEN 1 AND 7) <> 7 OR EXISTS (SELECT 1 FROM @Days WHERE [Day] NOT BETWEEN 1 AND 7)
            THROW 50612, 'INVALID_CALENDAR|Give all seven days, Monday to Sunday.', 1;
        IF EXISTS (SELECT 1 FROM @Days WHERE StartTime IS NULL OR EndTime IS NULL OR (IsWorking = 1 AND EndTime <= StartTime))
            THROW 50614, 'INVALID_HOURS|On each working day the end time must be after the start time.', 1;
        IF @Mode = 'Working' AND NOT EXISTS (SELECT 1 FROM @Days WHERE IsWorking = 1)
            THROW 50613, 'NO_WORKING_DAY|Switch on at least one working day, or use the 24 x 7 clock.', 1;
        IF EXISTS (SELECT 1 FROM @Holidays WHERE HolidayDate IS NULL OR Name IS NULL OR Name = N'' OR LEN(Name) > 100)
            THROW 50615, 'INVALID_HOLIDAY|Each holiday needs a date and a name of up to 100 characters.', 1;
        -- A non-working day keeps sensible hours so the row stays valid when it is switched on again.
        UPDATE @Days SET StartTime = '09:30', EndTime = '18:30' WHERE IsWorking = 0 AND EndTime <= StartTime;
    END;

    BEGIN TRANSACTION;
    DECLARE @Old NVARCHAR(MAX) = (SELECT
        (SELECT Priority AS priority, ResponseMinutes AS responseMinutes, ResolutionMinutes AS resolutionMinutes FROM Ticket.SlaPolicy WHERE TenantId = @TenantId FOR JSON PATH) AS sla,
        (SELECT FromStatus AS [from], ToStatus AS [to] FROM Ticket.WorkflowTransition WHERE TenantId = @TenantId FOR JSON PATH) AS workflow,
        (SELECT Mode FROM Ticket.SlaCalendar WHERE TenantId = @TenantId) AS slaClock,
        (SELECT [DayOfWeek] AS [day], IsWorking AS isWorking, CONVERT(CHAR(5), StartTime, 108) AS start, CONVERT(CHAR(5), EndTime, 108) AS [end] FROM Ticket.SlaWorkingDay WHERE TenantId = @TenantId ORDER BY [DayOfWeek] FOR JSON PATH) AS workingDays,
        (SELECT HolidayDate AS [date], Name AS name FROM Ticket.SlaHoliday WHERE TenantId = @TenantId ORDER BY HolidayDate FOR JSON PATH) AS holidays
        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);

    IF @CalendarJson IS NOT NULL
    BEGIN
        MERGE Ticket.SlaCalendar AS t
        USING (SELECT @TenantId AS TenantId) AS s ON t.TenantId = s.TenantId
        WHEN MATCHED THEN UPDATE SET Mode = @Mode, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
        WHEN NOT MATCHED THEN INSERT (TenantId, Mode, ModifiedBy) VALUES (@TenantId, @Mode, @UserId);
        DELETE FROM Ticket.SlaWorkingDay WHERE TenantId = @TenantId;
        INSERT INTO Ticket.SlaWorkingDay (TenantId, [DayOfWeek], IsWorking, StartTime, EndTime) SELECT @TenantId, [Day], IsWorking, StartTime, EndTime FROM @Days;
        DELETE FROM Ticket.SlaHoliday WHERE TenantId = @TenantId;
        INSERT INTO Ticket.SlaHoliday (TenantId, HolidayDate, Name) SELECT @TenantId, HolidayDate, Name FROM @Holidays;
    END;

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
        (SELECT FromStatus AS [from], ToStatus AS [to] FROM Ticket.WorkflowTransition WHERE TenantId = @TenantId FOR JSON PATH) AS workflow,
        (SELECT Mode FROM Ticket.SlaCalendar WHERE TenantId = @TenantId) AS slaClock,
        (SELECT [DayOfWeek] AS [day], IsWorking AS isWorking, CONVERT(CHAR(5), StartTime, 108) AS start, CONVERT(CHAR(5), EndTime, 108) AS [end] FROM Ticket.SlaWorkingDay WHERE TenantId = @TenantId ORDER BY [DayOfWeek] FOR JSON PATH) AS workingDays,
        (SELECT HolidayDate AS [date], Name AS name FROM Ticket.SlaHoliday WHERE TenantId = @TenantId ORDER BY HolidayDate FOR JSON PATH) AS holidays
        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Ticket', @EntityType = N'Settings', @EntityId = N'Ticket', @Action = 'Update',
         @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
END;
GO
