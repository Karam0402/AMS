/* Ticket categories with their default priority, default assignee and escalation contact. */
CREATE OR ALTER PROCEDURE Ticket.usp_Category_List
    @IncludeInactive BIT = 0,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    SELECT c.Code, c.Name, c.DefaultPriority, da.UserName AS DefaultAssigneeUserName, da.DisplayName AS DefaultAssigneeDisplayName,
           eu.UserName AS EscalationUserName, eu.DisplayName AS EscalationDisplayName, c.Description, c.IsActive,
           (SELECT COUNT_BIG(*) FROM Ticket.Ticket t WHERE t.TenantId = @TenantId AND t.CategoryId = c.CategoryId) AS TicketCount, c.RowVer
    FROM Ticket.Category c
    LEFT JOIN Security.UserAccount da ON da.UserId = c.DefaultAssigneeId
    LEFT JOIN Security.UserAccount eu ON eu.UserId = c.EscalationUserId
    WHERE c.TenantId = @TenantId AND (@IncludeInactive = 1 OR c.IsActive = 1)
    ORDER BY c.Name;
END;
GO
