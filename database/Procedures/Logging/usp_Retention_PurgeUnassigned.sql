/*
  System scope. Removes one batch of expired log rows that belong to no tenant (requests made before sign-in),
  using the default periods: API, database and client logs 90 days, security events 365 days.
*/
CREATE OR ALTER PROCEDURE Logging.usp_Retention_PurgeUnassigned
    @Kind           VARCHAR(10),
    @BatchSize      INT = 5000,
    @CorrelationId  VARCHAR(64) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @Kind NOT IN ('Api', 'Db', 'Client', 'Security')
        THROW 50203, 'INVALID_LOG_KIND|Log kind must be Api, Db, Client or Security.', 1;
    IF @BatchSize NOT BETWEEN 1 AND 10000
        THROW 50202, 'INVALID_PAGE_SIZE|Batch size must be between 1 and 10000.', 1;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME(), @Deleted INT = 0;
    DECLARE @Ids TABLE (Id BIGINT PRIMARY KEY);
    IF @Kind = 'Api'
        DELETE TOP (@BatchSize) FROM Logging.ApiExecutionLog WHERE TenantId IS NULL AND RequestAt < DATEADD(DAY, -90, @Now);
    ELSE IF @Kind = 'Db'
        DELETE TOP (@BatchSize) FROM Logging.DbExecutionLog WHERE TenantId IS NULL AND StartedAt < DATEADD(DAY, -90, @Now);
    ELSE IF @Kind = 'Client'
        DELETE TOP (@BatchSize) FROM Logging.ClientLog WHERE TenantId IS NULL AND OccurredAt < DATEADD(DAY, -90, @Now);
    SET @Deleted = @@ROWCOUNT;

    IF @Kind = 'Security'
    BEGIN
        EXEC sys.sp_set_session_context @key = N'AmsRetentionPurge', @value = 1;
        BEGIN TRY
            INSERT INTO @Ids (Id) SELECT TOP (@BatchSize) SecurityEventLogId FROM Logging.SecurityEventLog
            WHERE TenantId IS NULL AND OccurredAt < DATEADD(DAY, -365, @Now) ORDER BY SecurityEventLogId;
            SET @Deleted = @@ROWCOUNT;
            IF @Deleted > 0
                DELETE l FROM Logging.SecurityEventLog l INNER JOIN @Ids i ON i.Id = l.SecurityEventLogId;
            EXEC sys.sp_set_session_context @key = N'AmsRetentionPurge', @value = NULL;
        END TRY
        BEGIN CATCH
            EXEC sys.sp_set_session_context @key = N'AmsRetentionPurge', @value = NULL;
            THROW;
        END CATCH
    END

    SELECT @Deleted AS DeletedRows;
END;
GO
