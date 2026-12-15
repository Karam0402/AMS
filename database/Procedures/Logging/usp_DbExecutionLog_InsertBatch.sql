CREATE OR ALTER PROCEDURE Logging.usp_DbExecutionLog_InsertBatch
    @Rows Logging.DbExecutionLogType READONLY
AS
BEGIN
    SET NOCOUNT ON;
    INSERT INTO Logging.DbExecutionLog
        (TenantId, UserId, CorrelationId, ProcedureName, OperationId, ApiIdentifier, Module, StartedAt, EndedAt, DurationMs,
         RowsAffected, IsSuccess, SqlErrorNumber, ErrorMessage)
    SELECT TenantId, UserId, CorrelationId, ProcedureName, OperationId, ApiIdentifier, Module, StartedAt, EndedAt, DurationMs,
           RowsAffected, IsSuccess, SqlErrorNumber, ErrorMessage
    FROM @Rows;
END;
GO
