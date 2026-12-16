/* One plan with its next five due dates. */
CREATE OR ALTER PROCEDURE Maintenance.usp_Plan_Get
    @Code           NVARCHAR(50),
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT p.Code, p.Name, a.AssetTag, a.Name AS AssetName, p.Frequency, p.IntervalCount, p.StartDate, p.NextDueDate, p.LeadDays, p.Priority,
           u.UserName AS AssignedUserName, u.DisplayName AS AssignedUserDisplayName, p.EstimatedMinutes, p.EstimatedCost, p.Instructions,
           p.ChecklistJson, p.IsActive, p.LastGeneratedAt, p.CreatedAt, p.RowVer, up.UpcomingDates
    FROM Maintenance.[Plan] p
    OUTER APPLY (SELECT STRING_AGG(CONVERT(CHAR(10), d.Due, 23), ',') WITHIN GROUP (ORDER BY d.Due) AS UpcomingDates
                 FROM (SELECT Maintenance.fn_Occurrence(p.StartDate, p.Frequency, p.IntervalCount, p.NextOccurrence + n.n) AS Due
                       FROM (VALUES (0), (1), (2), (3), (4)) AS n (n)) d) up
    INNER JOIN Asset.vw_AssetRef a ON a.AssetId = p.AssetId AND a.TenantId = @TenantId
    LEFT JOIN Security.UserAccount u ON u.UserId = p.AssignedUserId
    WHERE p.TenantId = @TenantId AND p.Code = @Code;
END;
GO
