/*
  Saves screen text for one language: @ItemsJson is a JSON array of {"key": "...", "text": "..."}; an empty or null
  text removes the row (the key then falls back: organisation -> global -> English).
  @Scope 'global' writes Core.Translation (SYSTEM organisation only); 'tenant' writes the organisation's own wording.
  Returns how many rows were added, updated, removed and left as they were.
*/
CREATE OR ALTER PROCEDURE Core.usp_Translation_Save
    @LanguageCode   VARCHAR(10),
    @Scope          VARCHAR(10),
    @ItemsJson      NVARCHAR(MAX),
    @Source         NVARCHAR(50) = N'Screen',
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @Scope NOT IN ('global', 'tenant')
        THROW 50952, 'INVALID_SCOPE|Choose global or tenant.', 1;
    IF @Scope = 'global' AND NOT EXISTS (SELECT 1 FROM Core.Tenant WHERE TenantId = @TenantId AND Code = N'SYSTEM')
        THROW 53950, 'SYSTEM_ONLY|Only the SYSTEM organisation can add languages or change the global text.', 1;
    IF NOT EXISTS (SELECT 1 FROM Core.Language WHERE LanguageCode = @LanguageCode)
        THROW 51950, 'UNKNOWN_LANGUAGE|The language does not exist.', 1;
    IF ISJSON(@ItemsJson) = 0
        THROW 50953, 'INVALID_ITEMS|The text to save is not valid.', 1;

    DECLARE @Items TABLE (TextKey VARCHAR(200) PRIMARY KEY, Text NVARCHAR(2000) NULL);
    INSERT INTO @Items (TextKey, Text)
    SELECT k, MAX(t)
    FROM (SELECT LTRIM(RTRIM(j.[key])) AS k, NULLIF(LTRIM(RTRIM(j.[text])), N'') AS t
          FROM OPENJSON(@ItemsJson) WITH ([key] VARCHAR(300) '$.key', [text] NVARCHAR(4000) '$.text') j) x
    WHERE k IS NOT NULL AND k <> ''
    GROUP BY k;
    IF EXISTS (SELECT 1 FROM @Items WHERE TextKey LIKE '%[^A-Za-z0-9_.-]%')
        THROW 50954, 'INVALID_KEY|A key uses letters, digits, dots, dashes and underscores only, such as asset.form.department.', 1;
    IF EXISTS (SELECT 1 FROM @Items WHERE LEN(Text) > 2000)
        THROW 50955, 'TEXT_TOO_LONG|A text can be up to 2,000 characters.', 1;

    DECLARE @Added INT = 0, @Updated INT = 0, @Removed INT = 0, @Unchanged INT = 0;
    BEGIN TRANSACTION;
    IF @Scope = 'global'
    BEGIN
        SELECT @Unchanged = COUNT(*) FROM @Items i JOIN Core.Translation t ON t.LanguageCode = @LanguageCode AND t.TextKey = i.TextKey AND t.Text = i.Text;
        DELETE t FROM Core.Translation t JOIN @Items i ON i.TextKey = t.TextKey AND i.Text IS NULL WHERE t.LanguageCode = @LanguageCode;
        SET @Removed = @@ROWCOUNT;
        UPDATE t SET Text = i.Text, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
        FROM Core.Translation t JOIN @Items i ON i.TextKey = t.TextKey AND i.Text IS NOT NULL AND t.Text <> i.Text
        WHERE t.LanguageCode = @LanguageCode;
        SET @Updated = @@ROWCOUNT;
        INSERT INTO Core.Translation (LanguageCode, TextKey, Text, ModifiedBy)
        SELECT @LanguageCode, i.TextKey, i.Text, @UserId FROM @Items i
        WHERE i.Text IS NOT NULL AND NOT EXISTS (SELECT 1 FROM Core.Translation t WHERE t.LanguageCode = @LanguageCode AND t.TextKey = i.TextKey);
        SET @Added = @@ROWCOUNT;
    END
    ELSE
    BEGIN
        SELECT @Unchanged = COUNT(*) FROM @Items i JOIN Core.TenantTranslation t ON t.TenantId = @TenantId AND t.LanguageCode = @LanguageCode AND t.TextKey = i.TextKey AND t.Text = i.Text;
        DELETE t FROM Core.TenantTranslation t JOIN @Items i ON i.TextKey = t.TextKey AND i.Text IS NULL WHERE t.TenantId = @TenantId AND t.LanguageCode = @LanguageCode;
        SET @Removed = @@ROWCOUNT;
        UPDATE t SET Text = i.Text, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
        FROM Core.TenantTranslation t JOIN @Items i ON i.TextKey = t.TextKey AND i.Text IS NOT NULL AND t.Text <> i.Text
        WHERE t.TenantId = @TenantId AND t.LanguageCode = @LanguageCode;
        SET @Updated = @@ROWCOUNT;
        INSERT INTO Core.TenantTranslation (TenantId, LanguageCode, TextKey, Text, ModifiedBy)
        SELECT @TenantId, @LanguageCode, i.TextKey, i.Text, @UserId FROM @Items i
        WHERE i.Text IS NOT NULL AND NOT EXISTS (SELECT 1 FROM Core.TenantTranslation t WHERE t.TenantId = @TenantId AND t.LanguageCode = @LanguageCode AND t.TextKey = i.TextKey);
        SET @Added = @@ROWCOUNT;
    END;

    IF @Added + @Updated + @Removed > 0
    BEGIN
        DECLARE @VersionTenant INT = CASE WHEN @Scope = 'global' THEN 0 ELSE @TenantId END;
        UPDATE Core.TranslationVersion SET Version = Version + 1 WHERE TenantId = @VersionTenant AND LanguageCode = @LanguageCode;
        IF @@ROWCOUNT = 0
            INSERT INTO Core.TranslationVersion (TenantId, LanguageCode, Version) VALUES (@VersionTenant, @LanguageCode, 2);

        DECLARE @New NVARCHAR(MAX) = (SELECT @Scope AS scope, @Source AS source, @Added AS added, @Updated AS updated, @Removed AS removed,
                                             (SELECT TOP (50) TextKey AS [key], Text AS [text] FROM @Items ORDER BY TextKey FOR JSON PATH) AS items
                                      FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
        DECLARE @Module NVARCHAR(50) = CASE WHEN @Scope = 'global' THEN N'System' ELSE N'Platform' END;
        EXEC Logging.usp_BusinessAudit_Insert @Module = @Module, @EntityType = N'Translation', @EntityId = @LanguageCode, @Action = 'Update',
             @OldValues = NULL, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    END;
    COMMIT;
    SELECT @Added AS Added, @Updated AS Updated, @Removed AS Removed, @Unchanged AS Unchanged;
END;
GO
