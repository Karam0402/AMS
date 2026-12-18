/*
  The languages on offer, with how many keys each has text for (global text only). Runs before sign-in too (the
  sign-in page offers a language), so it takes no tenant. TotalKeys is the number of English keys.
*/
CREATE OR ALTER PROCEDURE Core.usp_Language_List
    @IncludeInactive BIT = 0
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Total INT = (SELECT COUNT(*) FROM Core.fn_TranslationEnglish());
    SELECT l.LanguageCode AS Code, l.Name, l.NativeName, l.IsRtl, l.SortOrder, l.IsActive,
           CASE WHEN l.LanguageCode = 'en' THEN @Total
                ELSE (SELECT COUNT(*) FROM Core.Translation t JOIN Core.fn_TranslationEnglish() e ON e.TextKey = t.TextKey
                      WHERE t.LanguageCode = l.LanguageCode) END AS TranslatedKeys,
           @Total AS TotalKeys,
           l.RowVer
    FROM Core.Language l
    WHERE l.IsActive = 1 OR @IncludeInactive = 1
    ORDER BY l.SortOrder, l.Name;
END;
GO
