/*
  Everything recorded for one correlation ID, limited to the caller's tenant.
  Results: 1 API calls, 2 stored procedure calls, 3 business audit rows, 4 security events, 5 client logs.
*/
CREATE OR ALTER PROCEDURE Logging.usp_Trace_GetByCorrelation
    @TraceCorrelationId VARCHAR(64),
    @TenantId           INT,
    @UserId             BIGINT,
    @CorrelationId      VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT ApiExecutionLogId, ApiName, ApiIdentifier, Module, HttpMethod, Path, StatusCode, IsSuccess, DurationMs,
           RequestAt, ResponseAt, UserId, RequestPayload, ErrorCode, ErrorMessage
    FROM Logging.ApiExecutionLog
    WHERE CorrelationId = @TraceCorrelationId AND TenantId = @TenantId
    ORDER BY RequestAt;

    SELECT DbExecutionLogId, ProcedureName, OperationId, ApiIdentifier, Module, StartedAt, EndedAt, DurationMs,
           RowsAffected, IsSuccess, SqlErrorNumber, ErrorMessage
    FROM Logging.DbExecutionLog
    WHERE CorrelationId = @TraceCorrelationId AND TenantId = @TenantId
    ORDER BY StartedAt;

    SELECT BusinessAuditLogId, Module, EntityType, EntityId, Action, ChangedFields, OldValues, NewValues, ChangedBy, ChangedAt
    FROM Logging.BusinessAuditLog
    WHERE CorrelationId = @TraceCorrelationId AND TenantId = @TenantId
    ORDER BY ChangedAt;

    SELECT SecurityEventLogId, EventType, IsSuccess, UserId, UserName, Detail, OccurredAt
    FROM Logging.SecurityEventLog
    WHERE CorrelationId = @TraceCorrelationId AND TenantId = @TenantId
    ORDER BY OccurredAt;

    SELECT ClientLogId, Level, Message, Url, OccurredAt
    FROM Logging.ClientLog
    WHERE CorrelationId = @TraceCorrelationId AND TenantId = @TenantId
    ORDER BY OccurredAt;
END;
GO
