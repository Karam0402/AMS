/* The fixed status types (Allotted, Unallotted, Discarded) with how many active statuses each has. */
CREATE OR ALTER PROCEDURE Core.usp_StatusType_List
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT t.Code, t.Name, t.Description, t.SortOrder,
           (SELECT COUNT(*) FROM Core.Status AS s WHERE s.TenantId = @TenantId AND s.StatusTypeId = t.StatusTypeId AND s.IsActive = 1) AS StatusCount
    FROM Core.StatusType AS t
    ORDER BY t.SortOrder;
END;
GO
