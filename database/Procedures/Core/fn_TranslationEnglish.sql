/*
  The global English text of every key: Core.Translation rows for 'en', plus the label of every menu option as
  menu.<CODE> (the Menus screen is where menu English is written; a Core.Translation row for the key wins over it).
*/
CREATE OR ALTER FUNCTION Core.fn_TranslationEnglish ()
RETURNS TABLE
AS
RETURN
    SELECT t.TextKey, t.Text
    FROM Core.Translation t
    WHERE t.LanguageCode = 'en'
    UNION ALL
    SELECT CAST('menu.' + m.Code AS VARCHAR(200)), m.Label
    FROM Core.Menu m
    WHERE NOT EXISTS (SELECT 1 FROM Core.Translation t WHERE t.LanguageCode = 'en' AND t.TextKey = 'menu.' + m.Code);
GO
