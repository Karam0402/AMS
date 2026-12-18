/* Business audit history for the caller's tenant (who changed what), newest first, keyset paged. */
CREATE OR ALTER PROCEDURE Logging.usp_BusinessAudit_List
    @FromUtc        DATETIME2(3),
    @ToUtc          DATETIME2(3),
    @FilterUserName NVARCHAR(100) = NULL,
    @Module         NVARCHAR(50) = NULL,
    @EntityType     NVARCHAR(100) = NULL,
    @EntityId       NVARCHAR(64) = NULL,
    @Action         VARCHAR(20) = NULL,
    @Search         NVARCHAR(100) = NULL,  -- record code starting with it, or anywhere in the old/new values (names)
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

    SET @Search = NULLIF(LTRIM(RTRIM(@Search)), N'');
    DECLARE @Esc NVARCHAR(210) = REPLACE(REPLACE(REPLACE(@Search, N'[', N'[[]'), N'_', N'[_]'), N'%', N'[%]');

    DECLARE @FilterUserId BIGINT = NULL;
    IF @FilterUserName IS NOT NULL
    BEGIN
        SELECT @FilterUserId = UserId FROM Security.UserAccount
        WHERE TenantId = @TenantId AND NormalizedUserName = UPPER(@FilterUserName);
        IF @FilterUserId IS NULL RETURN;
    END;

    SELECT TOP (@PageSize + 1)
           l.BusinessAuditLogId AS Id, l.ChangedAt, l.ChangedBy AS UserId, u.UserName, l.Module, l.EntityType, l.EntityId,
           l.Action, l.ChangedFields, l.OldValues, l.NewValues, l.CorrelationId
    FROM Logging.BusinessAuditLog l
    LEFT JOIN Security.UserAccount u ON u.UserId = l.ChangedBy AND u.TenantId = l.TenantId
    WHERE l.TenantId = @TenantId
      AND l.ChangedAt >= @FromUtc AND l.ChangedAt < @ToUtc
      AND (@BeforeId IS NULL OR l.BusinessAuditLogId < @BeforeId)
      AND (@FilterUserId IS NULL OR l.ChangedBy = @FilterUserId)
      AND (@Module IS NULL OR l.Module = @Module)
      AND (@EntityType IS NULL OR l.EntityType = @EntityType)
      AND (@EntityId IS NULL OR l.EntityId = @EntityId)
      AND (@Action IS NULL OR l.Action = @Action)
      AND (@Esc IS NULL OR l.EntityId LIKE @Esc + N'%' OR l.NewValues LIKE N'%' + @Esc + N'%' OR l.OldValues LIKE N'%' + @Esc + N'%')
    ORDER BY l.BusinessAuditLogId DESC
    OPTION (RECOMPILE);
END;
GO
