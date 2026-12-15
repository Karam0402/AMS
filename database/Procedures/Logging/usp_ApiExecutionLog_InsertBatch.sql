CREATE OR ALTER PROCEDURE Logging.usp_ApiExecutionLog_InsertBatch
    @Rows Logging.ApiExecutionLogType READONLY
AS
BEGIN
    SET NOCOUNT ON;
    INSERT INTO Logging.ApiExecutionLog
        (TenantId, UserId, CorrelationId, ApiName, ApiIdentifier, ApiConfigVersion, Module, HttpMethod, Path, QueryString,
         RequestAt, ResponseAt, DurationMs, StatusCode, IsSuccess, RequestPayload, ErrorCode, ErrorMessage, ExceptionDetail, ClientIp, UserAgent)
    SELECT TenantId, UserId, CorrelationId, ApiName, ApiIdentifier, ApiConfigVersion, Module, HttpMethod, Path, QueryString,
           RequestAt, ResponseAt, DurationMs, StatusCode, IsSuccess, RequestPayload, ErrorCode, ErrorMessage, ExceptionDetail, ClientIp, UserAgent
    FROM @Rows;
END;
GO
