/* Saves the signed-in user's own details. Only an active language and currency can be chosen. */
CREATE OR ALTER PROCEDURE Security.usp_User_SaveMyProfile
    @DisplayName     NVARCHAR(200),
    @Email           NVARCHAR(256) = NULL,
    @Phone           NVARCHAR(50) = NULL,
    @LanguageCode    VARCHAR(10) = NULL,
    @CurrencyCode    CHAR(3) = NULL,
    @LocationCode    NVARCHAR(50) = NULL,
    @DefaultScreen   NVARCHAR(100) = NULL,
    @ExpectedRowVer  BINARY(8) = NULL,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @LanguageCode IS NOT NULL AND NOT EXISTS (SELECT 1 FROM Core.Language WHERE LanguageCode = @LanguageCode AND IsActive = 1)
        THROW 50956, 'UNKNOWN_LANGUAGE|Choose one of the languages on offer.', 1;
    IF @CurrencyCode IS NOT NULL AND NOT EXISTS (SELECT 1 FROM Core.Currency WHERE CurrencyCode = @CurrencyCode AND IsActive = 1)
        THROW 50962, 'UNKNOWN_CURRENCY|Choose one of the currencies on offer.', 1;

    DECLARE @LocationId INT = NULL;
    IF @LocationCode IS NOT NULL
    BEGIN
        SET @LocationId = (SELECT LocationId FROM Core.Location WHERE TenantId = @TenantId AND Code = @LocationCode AND IsActive = 1 AND IsDeleted = 0);
        IF @LocationId IS NULL THROW 50104, 'UNKNOWN_LOCATION|The location does not exist.', 1;
    END;

    BEGIN TRANSACTION;
    DECLARE @RowVer BINARY(8), @PublicId UNIQUEIDENTIFIER;
    SELECT @RowVer = RowVer, @PublicId = PublicId
    FROM Security.UserAccount WITH (UPDLOCK, HOLDLOCK)
    WHERE UserId = @UserId AND TenantId = @TenantId AND IsDeleted = 0;
    IF @PublicId IS NULL
        THROW 51951, 'USER_NOT_FOUND|The user does not exist.', 1;
    IF @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52103, 'USER_CHANGED|Your profile was changed somewhere else. Reload and try again.', 1;

    DECLARE @Old NVARCHAR(MAX) = (
        SELECT u.DisplayName AS displayName, u.Email AS email, u.Phone AS phone, l.Code AS location,
               u.LanguageCode AS language, RTRIM(u.CurrencyCode) AS currency, u.DefaultScreen AS defaultScreen
        FROM Security.UserAccount AS u LEFT JOIN Core.Location AS l ON l.LocationId = u.LocationId
        WHERE u.UserId = @UserId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);

    UPDATE Security.UserAccount
    SET DisplayName = @DisplayName, Email = @Email, Phone = @Phone, LanguageCode = @LanguageCode, CurrencyCode = @CurrencyCode,
        LocationId = @LocationId, DefaultScreen = @DefaultScreen, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
    WHERE UserId = @UserId;

    DECLARE @New NVARCHAR(MAX) = (SELECT @DisplayName AS displayName, @Email AS email, @Phone AS phone, @LocationCode AS location,
        @LanguageCode AS language, @CurrencyCode AS currency, @DefaultScreen AS defaultScreen
        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    DECLARE @EntityId NVARCHAR(100) = CONVERT(NVARCHAR(100), @PublicId);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Platform', @EntityType = N'User', @EntityId = @EntityId, @Action = 'Update',
        @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
END;
GO
