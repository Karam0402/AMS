/* Adds or changes a language. English cannot be switched off. SYSTEM organisation only. Returns Created. */
CREATE OR ALTER PROCEDURE Core.usp_Language_Save
    @Code            VARCHAR(10),
    @Name            NVARCHAR(100),
    @NativeName      NVARCHAR(100),
    @IsRtl           BIT = 0,
    @SortOrder       INT = 0,
    @IsActive        BIT = 1,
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
    IF NOT EXISTS (SELECT 1 FROM Core.Tenant WHERE TenantId = @TenantId AND Code = N'SYSTEM')
        THROW 53950, 'SYSTEM_ONLY|Only the SYSTEM organisation can add languages or change the global text.', 1;
    IF NOT (@Code LIKE '[a-z][a-z]' OR @Code LIKE '[a-z][a-z]-[A-Z][A-Z]')
        THROW 50950, 'INVALID_LANGUAGE|A language code is two small letters, optionally with a country, such as hi or pt-BR.', 1;
    IF @Code = 'en' AND @IsActive = 0
        THROW 50951, 'ENGLISH_REQUIRED|English is the base language and cannot be switched off.', 1;

    BEGIN TRANSACTION;
    DECLARE @RowVer BINARY(8), @Exists BIT = 0, @Old NVARCHAR(MAX);
    SELECT @Exists = 1, @RowVer = RowVer,
           @Old = (SELECT Name AS name, NativeName AS nativeName, IsRtl AS isRtl, SortOrder AS sortOrder, IsActive AS isActive
                   FOR JSON PATH, WITHOUT_ARRAY_WRAPPER)
    FROM Core.Language WITH (UPDLOCK, HOLDLOCK) WHERE LanguageCode = @Code;
    IF @Exists = 1 AND @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52950, 'LANGUAGE_CHANGED|Someone else changed this language. Reload and try again.', 1;

    IF @Exists = 1
        UPDATE Core.Language
        SET Name = @Name, NativeName = @NativeName, IsRtl = @IsRtl, SortOrder = @SortOrder, IsActive = @IsActive,
            ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
        WHERE LanguageCode = @Code;
    ELSE
        INSERT INTO Core.Language (LanguageCode, Name, NativeName, IsRtl, SortOrder, IsActive, CreatedBy)
        VALUES (@Code, @Name, @NativeName, @IsRtl, @SortOrder, @IsActive, @UserId);

    DECLARE @New NVARCHAR(MAX) = (SELECT @Name AS name, @NativeName AS nativeName, @IsRtl AS isRtl, @SortOrder AS sortOrder, @IsActive AS isActive
                                  FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    DECLARE @Action VARCHAR(20) = CASE WHEN @Exists = 1 THEN 'Update' ELSE 'Create' END;
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'System', @EntityType = N'Language', @EntityId = @Code, @Action = @Action,
         @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT CAST(CASE WHEN @Exists = 1 THEN 0 ELSE 1 END AS BIT) AS Created;
END;
GO
