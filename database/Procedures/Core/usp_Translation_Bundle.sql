/*
  The screen text of one language for the signed-in user's organisation, merged: global English, then the
  organisation's English, then the global text of the language, then the organisation's text of the language.
  First result: Version, which changes whenever any of that text changes (the web app keeps a copy and asks for the
  version first). Second result (unless @VersionOnly): TextKey, Text.
*/
CREATE OR ALTER PROCEDURE Core.usp_Translation_Bundle
    @LanguageCode   VARCHAR(10),
    @VersionOnly    BIT = 0,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF NOT EXISTS (SELECT 1 FROM Core.Language WHERE LanguageCode = @LanguageCode AND IsActive = 1)
        SET @LanguageCode = 'en';

    SELECT @LanguageCode AS LanguageCode,
           CONCAT(@LanguageCode, '-',
                  (SELECT ISNULL(SUM(v.Version), 0) FROM Core.TranslationVersion v
                   WHERE v.TenantId IN (0, @TenantId) AND v.LanguageCode IN ('en', @LanguageCode)),
                  '-', (SELECT COUNT(*) FROM Core.Menu),
                  '-', (SELECT CONVERT(VARCHAR(30), MAX(ISNULL(ModifiedAt, CreatedAt)), 126) FROM Core.Menu)) AS Version;
    IF @VersionOnly = 1 RETURN;

    WITH Layers AS (
        SELECT e.TextKey, e.Text, 1 AS Layer FROM Core.fn_TranslationEnglish() e
        UNION ALL
        SELECT t.TextKey, t.Text, 2 FROM Core.TenantTranslation t WHERE t.TenantId = @TenantId AND t.LanguageCode = 'en'
        UNION ALL
        SELECT t.TextKey, t.Text, 3 FROM Core.Translation t WHERE t.LanguageCode = @LanguageCode AND @LanguageCode <> 'en'
        UNION ALL
        SELECT t.TextKey, t.Text, 4 FROM Core.TenantTranslation t WHERE t.TenantId = @TenantId AND t.LanguageCode = @LanguageCode AND @LanguageCode <> 'en'
    ), Ranked AS (
        SELECT TextKey, Text, ROW_NUMBER() OVER (PARTITION BY TextKey ORDER BY Layer DESC) AS Rn FROM Layers
    )
    SELECT TextKey, Text FROM Ranked WHERE Rn = 1;
END;
GO
