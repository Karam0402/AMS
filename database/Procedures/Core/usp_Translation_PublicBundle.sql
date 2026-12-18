/*
  The global screen text of one language, for the sign-in page (before a tenant is known): global English, then the
  global text of the language. Same results as Core.usp_Translation_Bundle.
*/
CREATE OR ALTER PROCEDURE Core.usp_Translation_PublicBundle
    @LanguageCode  VARCHAR(10),
    @VersionOnly   BIT = 0
AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS (SELECT 1 FROM Core.Language WHERE LanguageCode = @LanguageCode AND IsActive = 1)
        SET @LanguageCode = 'en';

    SELECT @LanguageCode AS LanguageCode,
           CONCAT(@LanguageCode, '-p',
                  (SELECT ISNULL(SUM(v.Version), 0) FROM Core.TranslationVersion v
                   WHERE v.TenantId = 0 AND v.LanguageCode IN ('en', @LanguageCode)),
                  '-', (SELECT COUNT(*) FROM Core.Menu)) AS Version;
    IF @VersionOnly = 1 RETURN;

    WITH Layers AS (
        SELECT e.TextKey, e.Text, 1 AS Layer FROM Core.fn_TranslationEnglish() e
        UNION ALL
        SELECT t.TextKey, t.Text, 3 FROM Core.Translation t WHERE t.LanguageCode = @LanguageCode AND @LanguageCode <> 'en'
    ), Ranked AS (
        SELECT TextKey, Text, ROW_NUMBER() OVER (PARTITION BY TextKey ORDER BY Layer DESC) AS Rn FROM Layers
    )
    SELECT TextKey, Text FROM Ranked WHERE Rn = 1;
END;
GO
