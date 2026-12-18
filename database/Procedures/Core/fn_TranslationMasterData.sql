/*
  The organisation's master data as translatable text: one key per item, data.<LIST>.<CODE>, with the item's name
  as its English text. Covers categories, statuses, conditions, departments and the Form Builder's own dropdown
  lists. Locations, vendors, brands and models are names of places and companies, so they are left out.
  A code that cannot be part of a key (a space, a slash) is left out too; the screens then show the name as it is.
*/
CREATE OR ALTER FUNCTION Core.fn_TranslationMasterData (@TenantId INT)
RETURNS TABLE
AS
RETURN
    SELECT x.TextKey, x.Text
    FROM (
        SELECT CAST('data.SYS_ASSET_CATEGORIES.' + CAST(c.Code AS VARCHAR(100)) AS VARCHAR(200)) AS TextKey, c.Name AS Text, c.Code
        FROM Core.Category c WHERE c.TenantId = @TenantId
        UNION ALL
        SELECT CAST('data.SYS_STATUSES.' + CAST(s.Code AS VARCHAR(100)) AS VARCHAR(200)), s.Name, s.Code
        FROM Core.Status s WHERE s.TenantId = @TenantId
        UNION ALL
        SELECT CAST('data.SYS_CONDITIONS.' + CAST(k.Code AS VARCHAR(100)) AS VARCHAR(200)), k.Name, k.Code
        FROM Core.Condition k WHERE k.TenantId = @TenantId
        UNION ALL
        SELECT CAST('data.SYS_DEPARTMENTS.' + CAST(d.Code AS VARCHAR(100)) AS VARCHAR(200)), d.Name, d.Code
        FROM Core.Department d WHERE d.TenantId = @TenantId AND d.IsDeleted = 0
        UNION ALL
        SELECT CAST('data.' + CAST(l.Code AS VARCHAR(80)) + '.' + CAST(i.Code AS VARCHAR(100)) AS VARCHAR(200)), i.Label, l.Code + N'.' + i.Code
        FROM Configuration.LookupItem i
        JOIN Configuration.LookupList l ON l.LookupListId = i.LookupListId AND l.TenantId = i.TenantId
        WHERE i.TenantId = @TenantId AND l.Code NOT LIKE N'SYS[_]%'
    ) x
    WHERE x.Code NOT LIKE N'%[^A-Za-z0-9_.-]%';
GO
