/* The full change history of one record (the History tab on every edit screen), newest first, keyset paged. */
CREATE OR ALTER PROCEDURE Logging.usp_BusinessAudit_EntityHistory
    @Module         NVARCHAR(50),
    @EntityType     NVARCHAR(100),
    @EntityId       NVARCHAR(64),
    @BeforeId       BIGINT = NULL,
    @PageSize       INT = 50,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @PageSize NOT BETWEEN 1 AND 500
        THROW 50202, 'INVALID_PAGE_SIZE|Page size must be between 1 and 500.', 1;

    SELECT TOP (@PageSize + 1)
           l.BusinessAuditLogId AS Id, l.ChangedAt, l.ChangedBy AS UserId, u.UserName, l.Module, l.EntityType, l.EntityId,
           l.Action, l.ChangedFields, l.OldValues, l.NewValues, l.CorrelationId
    FROM Logging.BusinessAuditLog l
    LEFT JOIN Security.UserAccount u ON u.UserId = l.ChangedBy AND u.TenantId = l.TenantId
    WHERE l.TenantId = @TenantId AND l.Module = @Module AND l.EntityType = @EntityType AND l.EntityId = @EntityId
      AND (@BeforeId IS NULL OR l.BusinessAuditLogId < @BeforeId)
    ORDER BY l.BusinessAuditLogId DESC;
END;
GO
