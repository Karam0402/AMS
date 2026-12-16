/*
  Deletes one batch of expired log rows of one kind for the caller's tenant and returns how many went.
  The caller repeats until fewer than @BatchSize rows come back. Cut-off dates come from Core.TenantSetting,
  whose CHECK constraints keep the minimums (API logs 7 days, security 90 days, audit 1 year), so the caller
  cannot ask for anything younger to be removed. Audit and security deletes also pass the triggers' own check.
  @Kind: Api, Db, Client, Security, Audit.  @RunDate starts or continues tonight's Logging.RetentionRun row.
*/
CREATE OR ALTER PROCEDURE Logging.usp_Retention_Purge
    @Kind           VARCHAR(10),
    @RunDate        DATE,
    @BatchSize      INT = 5000,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @Kind NOT IN ('Api', 'Db', 'Client', 'Security', 'Audit')
        THROW 50203, 'INVALID_LOG_KIND|Log kind must be Api, Db, Client, Security or Audit.', 1;
    IF @BatchSize NOT BETWEEN 1 AND 10000
        THROW 50202, 'INVALID_PAGE_SIZE|Batch size must be between 1 and 10000.', 1;

    DECLARE @ApiDays INT = 90, @SecDays INT = 365, @AuditDays INT = 2555;
    SELECT @ApiDays = ApiLogRetentionDays, @SecDays = SecurityLogRetentionDays, @AuditDays = AuditRetentionDays
    FROM Core.TenantSetting WHERE TenantId = @TenantId;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME(), @Deleted INT = 0;
    DECLARE @Ids TABLE (Id BIGINT PRIMARY KEY);

    IF NOT EXISTS (SELECT 1 FROM Logging.RetentionRun WHERE TenantId = @TenantId AND RunDate = @RunDate)
        INSERT INTO Logging.RetentionRun (TenantId, RunDate) VALUES (@TenantId, @RunDate);

    IF @Kind = 'Api'
    BEGIN
        DELETE TOP (@BatchSize) FROM Logging.ApiExecutionLog
        WHERE TenantId = @TenantId AND RequestAt < DATEADD(DAY, -@ApiDays, @Now);
        SET @Deleted = @@ROWCOUNT;
        UPDATE Logging.RetentionRun SET ApiRows += @Deleted WHERE TenantId = @TenantId AND RunDate = @RunDate;
    END
    ELSE IF @Kind = 'Db'
    BEGIN
        DELETE TOP (@BatchSize) FROM Logging.DbExecutionLog
        WHERE TenantId = @TenantId AND StartedAt < DATEADD(DAY, -@ApiDays, @Now);
        SET @Deleted = @@ROWCOUNT;
        UPDATE Logging.RetentionRun SET DbRows += @Deleted WHERE TenantId = @TenantId AND RunDate = @RunDate;
    END
    ELSE IF @Kind = 'Client'
    BEGIN
        DELETE TOP (@BatchSize) FROM Logging.ClientLog
        WHERE TenantId = @TenantId AND OccurredAt < DATEADD(DAY, -@ApiDays, @Now);
        SET @Deleted = @@ROWCOUNT;
        UPDATE Logging.RetentionRun SET ClientRows += @Deleted WHERE TenantId = @TenantId AND RunDate = @RunDate;
    END
    ELSE
    BEGIN
        -- The immutability triggers only let deletes through with this flag set on the connection.
        EXEC sys.sp_set_session_context @key = N'AmsRetentionPurge', @value = 1;
        BEGIN TRY
            IF @Kind = 'Security'
            BEGIN
                INSERT INTO @Ids (Id) SELECT TOP (@BatchSize) SecurityEventLogId FROM Logging.SecurityEventLog
                WHERE TenantId = @TenantId AND OccurredAt < DATEADD(DAY, -@SecDays, @Now) ORDER BY SecurityEventLogId;
                SET @Deleted = @@ROWCOUNT;
                IF @Deleted > 0
                    DELETE l FROM Logging.SecurityEventLog l INNER JOIN @Ids i ON i.Id = l.SecurityEventLogId;
                UPDATE Logging.RetentionRun SET SecurityRows += @Deleted WHERE TenantId = @TenantId AND RunDate = @RunDate;
            END
            ELSE
            BEGIN
                INSERT INTO @Ids (Id) SELECT TOP (@BatchSize) BusinessAuditLogId FROM Logging.BusinessAuditLog
                WHERE TenantId = @TenantId AND ChangedAt < DATEADD(DAY, -@AuditDays, @Now) ORDER BY BusinessAuditLogId;
                SET @Deleted = @@ROWCOUNT;
                IF @Deleted > 0
                    DELETE l FROM Logging.BusinessAuditLog l INNER JOIN @Ids i ON i.Id = l.BusinessAuditLogId;
                UPDATE Logging.RetentionRun SET AuditRows += @Deleted WHERE TenantId = @TenantId AND RunDate = @RunDate;
            END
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
