/*
  API calls for the caller's tenant, newest first, one page at a time (keyset: pass the last row's id as @BeforeId).
  Returns @PageSize + 1 rows at most; the extra row only tells the caller there is another page.
*/
CREATE OR ALTER PROCEDURE Logging.usp_ApiLog_List
    @FromUtc        DATETIME2(3),
    @ToUtc          DATETIME2(3),
    @FilterUserName NVARCHAR(100) = NULL,
    @Endpoint       NVARCHAR(200) = NULL,   -- prefix of the API name, endpoint id or path
    @MinStatus      SMALLINT = NULL,
    @MaxStatus      SMALLINT = NULL,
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

    DECLARE @FilterUserId BIGINT = NULL;
    IF @FilterUserName IS NOT NULL
    BEGIN
        SELECT @FilterUserId = UserId FROM Security.UserAccount
        WHERE TenantId = @TenantId AND NormalizedUserName = UPPER(@FilterUserName);
        IF @FilterUserId IS NULL RETURN;  -- unknown user: nothing to show (empty result set is still expected)
    END;

    DECLARE @Like NVARCHAR(410) = CASE WHEN @Endpoint IS NULL THEN NULL
        ELSE REPLACE(REPLACE(REPLACE(@Endpoint, N'[', N'[[]'), N'%', N'[%]'), N'_', N'[_]') + N'%' END;

    SELECT TOP (@PageSize + 1)
           l.ApiExecutionLogId AS Id, l.RequestAt, l.UserId, u.UserName, l.HttpMethod, l.Path, l.ApiName, l.ApiIdentifier,
           l.Module, l.StatusCode, l.IsSuccess, l.DurationMs, l.ErrorCode, l.ErrorMessage, l.ClientIp, l.CorrelationId
    FROM Logging.ApiExecutionLog l
    LEFT JOIN Security.UserAccount u ON u.UserId = l.UserId AND u.TenantId = l.TenantId
    WHERE l.TenantId = @TenantId
      AND l.RequestAt >= @FromUtc AND l.RequestAt < @ToUtc
      AND (@BeforeId IS NULL OR l.ApiExecutionLogId < @BeforeId)
      AND (@FilterUserId IS NULL OR l.UserId = @FilterUserId)
      AND (@Like IS NULL OR l.ApiName LIKE @Like OR l.ApiIdentifier LIKE @Like OR l.Path LIKE @Like)
      AND (@MinStatus IS NULL OR l.StatusCode >= @MinStatus)
      AND (@MaxStatus IS NULL OR l.StatusCode <= @MaxStatus)
      AND (@MinDurationMs IS NULL OR l.DurationMs >= @MinDurationMs)
      AND (@FailedOnly = 0 OR l.IsSuccess = 0)
    ORDER BY l.ApiExecutionLogId DESC
    OPTION (RECOMPILE);
END;
GO
