/* Dropdown lists with their active item counts. */
CREATE OR ALTER PROCEDURE Configuration.usp_LookupList_List
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT l.Code, l.Name, l.IsActive,
           (SELECT COUNT(*) FROM Configuration.LookupItem AS i WHERE i.LookupListId = l.LookupListId AND i.IsActive = 1) AS ItemCount
    FROM Configuration.LookupList AS l
    WHERE l.TenantId = @TenantId
    ORDER BY l.Name, l.Code;
END;
GO
