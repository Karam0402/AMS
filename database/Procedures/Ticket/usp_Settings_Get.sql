/* The SLA targets per priority, the workflow in force (the tenant's own or the built-in defaults), and the SLA clock:
   mode, the seven weekdays (Monday 09:30-18:30 working by default, weekend off) and the holidays. */
CREATE OR ALTER PROCEDURE Ticket.usp_Settings_Get
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT d.Priority, ISNULL(s.ResponseMinutes, d.ResponseMinutes) AS ResponseMinutes, ISNULL(s.ResolutionMinutes, d.ResolutionMinutes) AS ResolutionMinutes,
           CAST(CASE WHEN s.Priority IS NULL THEN 1 ELSE 0 END AS BIT) AS IsDefault
    FROM Ticket.fn_SlaDefaults() d
    LEFT JOIN Ticket.SlaPolicy s ON s.TenantId = @TenantId AND s.Priority = d.Priority
    ORDER BY CASE d.Priority WHEN 'Critical' THEN 1 WHEN 'High' THEN 2 WHEN 'Medium' THEN 3 ELSE 4 END;

    DECLARE @Custom BIT = CASE WHEN EXISTS (SELECT 1 FROM Ticket.WorkflowTransition WHERE TenantId = @TenantId) THEN 1 ELSE 0 END;
    SELECT FromStatus, ToStatus FROM Ticket.WorkflowTransition WHERE @Custom = 1 AND TenantId = @TenantId
    UNION ALL
    SELECT FromStatus, ToStatus FROM Ticket.fn_WorkflowDefaults() WHERE @Custom = 0;

    SELECT @Custom AS IsCustomWorkflow;

    SELECT ISNULL(c.Mode, '24x7') AS Mode
    FROM (SELECT 1 AS x) one LEFT JOIN Ticket.SlaCalendar c ON c.TenantId = @TenantId;

    SELECT d.[Day], ISNULL(w.IsWorking, CAST(CASE WHEN d.[Day] <= 5 THEN 1 ELSE 0 END AS BIT)) AS IsWorking,
           CONVERT(CHAR(5), ISNULL(w.StartTime, '09:30'), 108) AS StartTime, CONVERT(CHAR(5), ISNULL(w.EndTime, '18:30'), 108) AS EndTime
    FROM (VALUES (1), (2), (3), (4), (5), (6), (7)) d([Day])
    LEFT JOIN Ticket.SlaWorkingDay w ON w.TenantId = @TenantId AND w.[DayOfWeek] = d.[Day]
    ORDER BY d.[Day];

    SELECT CONVERT(CHAR(10), HolidayDate, 23) AS [Date], Name FROM Ticket.SlaHoliday WHERE TenantId = @TenantId ORDER BY HolidayDate;
END;
GO
