/* Built-in field types for the Form Builder palette. */
CREATE OR ALTER PROCEDURE Configuration.usp_FieldType_List
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT Code, Name, DataType, SortOrder
    FROM Configuration.FieldType
    WHERE IsActive = 1
    ORDER BY SortOrder, Code;
END;
GO
