/* Sign-in and other security events for the caller's tenant, newest first, keyset paged. */
CREATE OR ALTER PROCEDURE Logging.usp_SecurityEvent_List
    @FromUtc        DATETIME2(3),
    @ToUtc          DATETIME2(3),
    @FilterUserName NVARCHAR(100) = NULL,  -- the name typed at sign-in, so failed attempts for unknown names show too
    @EventType      VARCHAR(50) = NULL,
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

    SELECT TOP (@PageSize + 1)
           l.SecurityEventLogId AS Id, l.OccurredAt, l.UserId, l.UserName, l.EventType, l.IsSuccess, l.Detail,
           l.ClientIp, l.UserAgent, l.CorrelationId
    FROM Logging.SecurityEventLog l
    WHERE l.TenantId = @TenantId
      AND l.OccurredAt >= @FromUtc AND l.OccurredAt < @ToUtc
      AND (@BeforeId IS NULL OR l.SecurityEventLogId < @BeforeId)
      AND (@FilterUserName IS NULL OR l.UserName = @FilterUserName)
      AND (@EventType IS NULL OR l.EventType = @EventType)
      AND (@FailedOnly = 0 OR l.IsSuccess = 0)
    ORDER BY l.SecurityEventLogId DESC
    OPTION (RECOMPILE);
END;
GO
