/*
  The signed-in user's own language (the language switcher in the top bar). NULL goes back to the organisation's.
  Only an active language can be chosen.
*/
CREATE OR ALTER PROCEDURE Security.usp_User_SetMyLanguage
    @LanguageCode   VARCHAR(10) = NULL,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @LanguageCode IS NOT NULL AND NOT EXISTS (SELECT 1 FROM Core.Language WHERE LanguageCode = @LanguageCode AND IsActive = 1)
        THROW 50956, 'UNKNOWN_LANGUAGE|Choose one of the languages on offer.', 1;

    DECLARE @Old VARCHAR(10);
    SELECT @Old = LanguageCode FROM Security.UserAccount WHERE UserId = @UserId AND TenantId = @TenantId;
    IF @@ROWCOUNT = 0
        THROW 51951, 'USER_NOT_FOUND|The user does not exist.', 1;

    BEGIN TRANSACTION;
    UPDATE Security.UserAccount SET LanguageCode = @LanguageCode, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
    WHERE UserId = @UserId AND TenantId = @TenantId;
    DECLARE @OldJson NVARCHAR(MAX) = (SELECT @Old AS languageCode FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    DECLARE @NewJson NVARCHAR(MAX) = (SELECT @LanguageCode AS languageCode FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    DECLARE @Id NVARCHAR(64) = CAST(@UserId AS NVARCHAR(64));
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Platform', @EntityType = N'User', @EntityId = @Id, @Action = 'Update',
         @ChangedFields = N'["languageCode"]', @OldValues = @OldJson, @NewValues = @NewJson, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
END;
GO
