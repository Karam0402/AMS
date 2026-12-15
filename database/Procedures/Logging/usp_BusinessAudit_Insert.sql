/* Called by module procedures inside their own transaction, so the audit row commits or rolls back with the change. */
CREATE OR ALTER PROCEDURE Logging.usp_BusinessAudit_Insert
    @Module         NVARCHAR(50),
    @EntityType     NVARCHAR(100),
    @EntityId       NVARCHAR(64),
    @Action         VARCHAR(20),
    @ChangedFields  NVARCHAR(MAX) = NULL,
    @OldValues      NVARCHAR(MAX) = NULL,
    @NewValues      NVARCHAR(MAX) = NULL,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    INSERT INTO Logging.BusinessAuditLog (TenantId, Module, EntityType, EntityId, Action, ChangedFields, OldValues, NewValues, ChangedBy, CorrelationId)
    VALUES (@TenantId, @Module, @EntityType, @EntityId, @Action, @ChangedFields, @OldValues, @NewValues, @UserId, @CorrelationId);
END;
GO
