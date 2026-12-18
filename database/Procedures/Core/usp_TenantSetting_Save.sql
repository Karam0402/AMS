/*
  Saves the tenant's settings. Limits below the product minimums are refused (50110 INVALID_SETTING).
  @ExpectedRowVer guards against overwriting someone else's change.
*/
CREATE OR ALTER PROCEDURE Core.usp_TenantSetting_Save
    @TimeZone                  NVARCHAR(64),
    @DateFormat                NVARCHAR(20),
    @CurrencyCode              CHAR(3),
    @LanguageCode              VARCHAR(10) = NULL,
    @PasswordMinLength         INT,
    @PasswordHistoryCount      INT,
    @MaxFailedAttempts         INT,
    @LockoutMinutes            INT,
    @ApiLogRetentionDays       INT,
    @SecurityLogRetentionDays  INT,
    @AuditRetentionDays        INT,
    @ExpectedRowVer            BINARY(8) = NULL,
    @TenantId                  INT,
    @UserId                    BIGINT,
    @CorrelationId             VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SET @LanguageCode = COALESCE(NULLIF(LTRIM(RTRIM(@LanguageCode)), ''), 'en');
    IF @LanguageCode NOT LIKE '[a-z][a-z]' AND @LanguageCode NOT LIKE '[a-z][a-z]-[A-Z][A-Z]'
        THROW 50110, 'INVALID_SETTING|Language must be a code such as en or en-IN.', 1;
    IF @PasswordMinLength NOT BETWEEN 10 AND 128 OR @PasswordHistoryCount NOT BETWEEN 5 AND 24
        THROW 50110, 'INVALID_SETTING|Password length must be 10 to 128 and history 5 to 24.', 1;
    IF @MaxFailedAttempts NOT BETWEEN 3 AND 5 OR @LockoutMinutes NOT BETWEEN 15 AND 1440
        THROW 50110, 'INVALID_SETTING|Failed attempts must be 3 to 5 and lockout 15 to 1440 minutes.', 1;
    IF @ApiLogRetentionDays NOT BETWEEN 7 AND 3650 OR @SecurityLogRetentionDays NOT BETWEEN 90 AND 3650
       OR @AuditRetentionDays NOT BETWEEN 365 AND 36500
        THROW 50110, 'INVALID_SETTING|Retention is out of range (API logs 7+, security 90+, audit 365+ days).', 1;

    BEGIN TRANSACTION;
    IF NOT EXISTS (SELECT 1 FROM Core.TenantSetting WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId)
        INSERT INTO Core.TenantSetting (TenantId) VALUES (@TenantId);

    DECLARE @RowVer BINARY(8) = (SELECT RowVer FROM Core.TenantSetting WITH (UPDLOCK) WHERE TenantId = @TenantId);
    IF @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52107, 'SETTINGS_CHANGED|Someone else changed the settings. Reload and try again.', 1;

    DECLARE @Old NVARCHAR(MAX) = (
        SELECT TimeZone, DateFormat, CurrencyCode, LanguageCode, PasswordMinLength, PasswordHistoryCount, MaxFailedAttempts, LockoutMinutes,
               ApiLogRetentionDays, SecurityLogRetentionDays, AuditRetentionDays
        FROM Core.TenantSetting WHERE TenantId = @TenantId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);

    UPDATE Core.TenantSetting
    SET TimeZone = @TimeZone, DateFormat = @DateFormat, CurrencyCode = @CurrencyCode, LanguageCode = @LanguageCode,
        PasswordMinLength = @PasswordMinLength, PasswordHistoryCount = @PasswordHistoryCount,
        MaxFailedAttempts = @MaxFailedAttempts, LockoutMinutes = @LockoutMinutes,
        ApiLogRetentionDays = @ApiLogRetentionDays, SecurityLogRetentionDays = @SecurityLogRetentionDays,
        AuditRetentionDays = @AuditRetentionDays, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
    WHERE TenantId = @TenantId;

    DECLARE @New NVARCHAR(MAX) = (
        SELECT TimeZone, DateFormat, CurrencyCode, LanguageCode, PasswordMinLength, PasswordHistoryCount, MaxFailedAttempts, LockoutMinutes,
               ApiLogRetentionDays, SecurityLogRetentionDays, AuditRetentionDays
        FROM Core.TenantSetting WHERE TenantId = @TenantId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    DECLARE @EntityId NVARCHAR(64) = CONVERT(NVARCHAR(64), @TenantId);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Platform', @EntityType = N'TenantSetting', @EntityId = @EntityId,
        @Action = 'Update', @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
END;
GO
