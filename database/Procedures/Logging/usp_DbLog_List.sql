/* Stored procedure calls for the caller's tenant, newest first, keyset paged like Logging.usp_ApiLog_List. */
CREATE OR ALTER PROCEDURE Logging.usp_DbLog_List
    @FromUtc        DATETIME2(3),
    @ToUtc          DATETIME2(3),
    @ProcedureName  NVARCHAR(256) = NULL,  -- prefix, e.g. Asset. or Core.usp_Location
    @MinDurationMs  INT = NULL,
    @FailedOnly     BIT = 0,
    @BeforeId       BIGINT = NULL,
    @PageSize       INT = 100,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @FromUtc IS NULL OR @ToUtc IS NULL OR @FromUtc >= @ToUtc
        THROW 50201, 'INVALID_DATE_RANGE|Choose a start date before the end date.', 1;
    IF @PageSize NOT BETWEEN 1 AND 5000
        THROW 50202, 'INVALID_PAGE_SIZE|Page size must be between 1 and 5000.', 1;

    DECLARE @Like NVARCHAR(530) = CASE WHEN @ProcedureName IS NULL THEN NULL
        ELSE REPLACE(REPLACE(REPLACE(@ProcedureName, N'[', N'[[]'), N'%', N'[%]'), N'_', N'[_]') + N'%' END;

    SELECT TOP (@PageSize + 1)
           l.DbExecutionLogId AS Id, l.StartedAt, l.UserId, u.UserName, l.ProcedureName, l.ApiIdentifier, l.Module,
           l.DurationMs, l.RowsAffected, l.IsSuccess, l.SqlErrorNumber, l.ErrorMessage, l.CorrelationId
    FROM Logging.DbExecutionLog l
    LEFT JOIN Security.UserAccount u ON u.UserId = l.UserId AND u.TenantId = l.TenantId
    WHERE l.TenantId = @TenantId
      AND l.StartedAt >= @FromUtc AND l.StartedAt < @ToUtc
      AND (@BeforeId IS NULL OR l.DbExecutionLogId < @BeforeId)
      AND (@Like IS NULL OR l.ProcedureName LIKE @Like)
      AND (@MinDurationMs IS NULL OR l.DurationMs >= @MinDurationMs)
      AND (@FailedOnly = 0 OR l.IsSuccess = 0)
    ORDER BY l.DbExecutionLogId DESC
    OPTION (RECOMPILE);
END;
GO
