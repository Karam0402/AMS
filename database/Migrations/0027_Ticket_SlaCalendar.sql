/*
  SLA working time. A tenant can keep the 24 x 7 clock or count only working time:
  - Ticket.SlaCalendar: the clock mode ('24x7' or 'Working'). No row = 24 x 7.
  - Ticket.SlaWorkingDay: per weekday (1 = Monday ... 7 = Sunday) whether it is a working day and its hours.
  - Ticket.SlaHoliday: whole days when the clock stops.
  Times are local to the tenant's time zone (Core.TenantSetting.TimeZone).
  Ticket.fn_SlaAddMinutes and Ticket.fn_SlaMinutesBetween do the counting for due times and time on hold.
*/
CREATE TABLE Ticket.SlaCalendar
(
    TenantId    INT            NOT NULL,
    Mode        VARCHAR(8)     NOT NULL CONSTRAINT DF_SlaCalendar_Mode DEFAULT '24x7',
    RowVer      ROWVERSION     NOT NULL,
    ModifiedBy  BIGINT         NULL,
    ModifiedAt  DATETIME2(3)   NOT NULL CONSTRAINT DF_SlaCalendar_ModifiedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_SlaCalendar PRIMARY KEY CLUSTERED (TenantId),
    CONSTRAINT FK_SlaCalendar_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT CK_SlaCalendar_Mode CHECK (Mode IN ('24x7', 'Working'))
);
GO

CREATE TABLE Ticket.SlaWorkingDay
(
    TenantId    INT       NOT NULL,
    [DayOfWeek] TINYINT   NOT NULL,   -- 1 = Monday ... 7 = Sunday (ISO)
    IsWorking   BIT       NOT NULL,
    StartTime   TIME(0)   NOT NULL,
    EndTime     TIME(0)   NOT NULL,
    CONSTRAINT PK_SlaWorkingDay PRIMARY KEY CLUSTERED (TenantId, [DayOfWeek]),
    CONSTRAINT FK_SlaWorkingDay_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT CK_SlaWorkingDay_Day CHECK ([DayOfWeek] BETWEEN 1 AND 7),
    CONSTRAINT CK_SlaWorkingDay_Hours CHECK (EndTime > StartTime)
);
GO

CREATE TABLE Ticket.SlaHoliday
(
    TenantId     INT            NOT NULL,
    HolidayDate  DATE           NOT NULL,
    Name         NVARCHAR(100)  NOT NULL,
    CONSTRAINT PK_SlaHoliday PRIMARY KEY CLUSTERED (TenantId, HolidayDate),
    CONSTRAINT FK_SlaHoliday_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId)
);
GO

ALTER SECURITY POLICY Security.TenantIsolationPolicy
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Ticket.SlaCalendar,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Ticket.SlaCalendar,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Ticket.SlaWorkingDay,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Ticket.SlaWorkingDay,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Ticket.SlaHoliday,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Ticket.SlaHoliday;
GO

/* The tenant's time zone as a name AT TIME ZONE understands (Windows names; a few common IANA names are mapped). */
CREATE OR ALTER FUNCTION Ticket.fn_SlaTimeZone (@TenantId INT)
RETURNS NVARCHAR(64)
AS
BEGIN
    DECLARE @Zone NVARCHAR(64) = ISNULL((SELECT TimeZone FROM Core.TenantSetting WHERE TenantId = @TenantId), N'India Standard Time');
    SET @Zone = CASE @Zone
        WHEN N'Asia/Kolkata' THEN N'India Standard Time'
        WHEN N'Asia/Calcutta' THEN N'India Standard Time'
        WHEN N'Asia/Dubai' THEN N'Arabian Standard Time'
        WHEN N'Asia/Singapore' THEN N'Singapore Standard Time'
        WHEN N'Europe/London' THEN N'GMT Standard Time'
        WHEN N'America/New_York' THEN N'Eastern Standard Time'
        WHEN N'Etc/UTC' THEN N'UTC'
        ELSE @Zone END;
    IF NOT EXISTS (SELECT 1 FROM sys.time_zone_info WHERE name = @Zone) SET @Zone = N'UTC';
    RETURN @Zone;
END;
GO

/*
  The UTC time that is @Minutes of SLA time after @StartUtc. On the 24 x 7 clock that is plain DATEADD; on working time
  only the working hours of working days that are not holidays count.
*/
CREATE OR ALTER FUNCTION Ticket.fn_SlaAddMinutes (@TenantId INT, @StartUtc DATETIME2(3), @Minutes INT)
RETURNS DATETIME2(3)
AS
BEGIN
    IF @Minutes <= 0 RETURN @StartUtc;
    IF ISNULL((SELECT Mode FROM Ticket.SlaCalendar WHERE TenantId = @TenantId), '24x7') <> 'Working'
       OR NOT EXISTS (SELECT 1 FROM Ticket.SlaWorkingDay WHERE TenantId = @TenantId AND IsWorking = 1)
        RETURN DATEADD(MINUTE, @Minutes, @StartUtc);

    DECLARE @Zone NVARCHAR(64) = Ticket.fn_SlaTimeZone(@TenantId);
    DECLARE @Local DATETIME2(3) = CAST(CAST(@StartUtc AS DATETIMEOFFSET(3)) AT TIME ZONE @Zone AS DATETIME2(3));
    DECLARE @Left BIGINT = CAST(@Minutes AS BIGINT) * 60;   -- seconds still to count
    DECLARE @Day DATE, @Dow TINYINT, @From DATETIME2(3), @To DATETIME2(3), @Avail BIGINT, @Guard INT = 0;

    WHILE @Guard < 3700   -- about ten years of days: more than the longest target allows
    BEGIN
        SET @Guard += 1;
        SET @Day = CAST(@Local AS DATE);
        SET @Dow = (DATEDIFF(DAY, '19000101', @Day) % 7) + 1;   -- 1900-01-01 was a Monday
        SELECT @From = NULL, @To = NULL;
        SELECT @From = DATEADD(SECOND, DATEDIFF(SECOND, CAST('00:00' AS TIME(0)), w.StartTime), CAST(@Day AS DATETIME2(3))),
               @To = DATEADD(SECOND, DATEDIFF(SECOND, CAST('00:00' AS TIME(0)), w.EndTime), CAST(@Day AS DATETIME2(3)))
        FROM Ticket.SlaWorkingDay w
        WHERE w.TenantId = @TenantId AND w.[DayOfWeek] = @Dow AND w.IsWorking = 1
          AND NOT EXISTS (SELECT 1 FROM Ticket.SlaHoliday h WHERE h.TenantId = @TenantId AND h.HolidayDate = @Day);
        IF @From IS NOT NULL
        BEGIN
            IF @Local < @From SET @Local = @From;
            IF @Local < @To
            BEGIN
                SET @Avail = DATEDIFF_BIG(SECOND, @Local, @To);
                IF @Left <= @Avail
                    RETURN CAST((DATEADD(SECOND, CAST(@Left AS INT), @Local) AT TIME ZONE @Zone) AT TIME ZONE 'UTC' AS DATETIME2(3));
                SET @Left -= @Avail;
            END;
        END;
        SET @Local = CAST(DATEADD(DAY, 1, @Day) AS DATETIME2(3));
    END;
    RETURN DATEADD(MINUTE, @Minutes, @StartUtc);
END;
GO

/* Minutes of SLA time between two UTC times (0 when @ToUtc is not after @FromUtc). */
CREATE OR ALTER FUNCTION Ticket.fn_SlaMinutesBetween (@TenantId INT, @FromUtc DATETIME2(3), @ToUtc DATETIME2(3))
RETURNS INT
AS
BEGIN
    IF @FromUtc IS NULL OR @ToUtc IS NULL OR @ToUtc <= @FromUtc RETURN 0;
    IF ISNULL((SELECT Mode FROM Ticket.SlaCalendar WHERE TenantId = @TenantId), '24x7') <> 'Working'
       OR NOT EXISTS (SELECT 1 FROM Ticket.SlaWorkingDay WHERE TenantId = @TenantId AND IsWorking = 1)
        RETURN DATEDIFF(MINUTE, @FromUtc, @ToUtc);

    DECLARE @Zone NVARCHAR(64) = Ticket.fn_SlaTimeZone(@TenantId);
    DECLARE @Local DATETIME2(3) = CAST(CAST(@FromUtc AS DATETIMEOFFSET(3)) AT TIME ZONE @Zone AS DATETIME2(3));
    DECLARE @End DATETIME2(3) = CAST(CAST(@ToUtc AS DATETIMEOFFSET(3)) AT TIME ZONE @Zone AS DATETIME2(3));
    DECLARE @Total BIGINT = 0, @Day DATE, @Dow TINYINT, @From DATETIME2(3), @To DATETIME2(3), @Guard INT = 0;

    WHILE @Local < @End AND @Guard < 3700
    BEGIN
        SET @Guard += 1;
        SET @Day = CAST(@Local AS DATE);
        SET @Dow = (DATEDIFF(DAY, '19000101', @Day) % 7) + 1;
        SELECT @From = NULL, @To = NULL;
        SELECT @From = DATEADD(SECOND, DATEDIFF(SECOND, CAST('00:00' AS TIME(0)), w.StartTime), CAST(@Day AS DATETIME2(3))),
               @To = DATEADD(SECOND, DATEDIFF(SECOND, CAST('00:00' AS TIME(0)), w.EndTime), CAST(@Day AS DATETIME2(3)))
        FROM Ticket.SlaWorkingDay w
        WHERE w.TenantId = @TenantId AND w.[DayOfWeek] = @Dow AND w.IsWorking = 1
          AND NOT EXISTS (SELECT 1 FROM Ticket.SlaHoliday h WHERE h.TenantId = @TenantId AND h.HolidayDate = @Day);
        IF @From IS NOT NULL
        BEGIN
            IF @From < @Local SET @From = @Local;
            IF @To > @End SET @To = @End;
            IF @To > @From SET @Total += DATEDIFF_BIG(SECOND, @From, @To);
        END;
        SET @Local = CAST(DATEADD(DAY, 1, @Day) AS DATETIME2(3));
    END;
    RETURN CAST(@Total / 60 AS INT);
END;
GO
