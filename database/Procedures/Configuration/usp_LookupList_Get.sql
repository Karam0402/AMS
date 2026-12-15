/* One dropdown list. Result 1: the list (no row if not found). Result 2: its items, in display order. */
CREATE OR ALTER PROCEDURE Configuration.usp_LookupList_Get
    @ListCode       NVARCHAR(50),
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @ListId INT = (SELECT LookupListId FROM Configuration.LookupList WHERE TenantId = @TenantId AND Code = @ListCode);

    SELECT Code, Name, IsActive FROM Configuration.LookupList WHERE LookupListId = @ListId;

    SELECT Code, Label, SortOrder, IsActive
    FROM Configuration.LookupItem
    WHERE LookupListId = @ListId
    ORDER BY SortOrder, Label;
END;
GO
