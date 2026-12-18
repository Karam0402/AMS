/*
  Platform › Languages: the languages master (Core.Language), kept by the SYSTEM organisation.
  Every Language dropdown reads it (lookup list SYS_LANGUAGES). Mapped to the CORE product.
*/
DECLARE @Platform INT = (SELECT MenuId FROM Core.Menu WHERE Code = 'PLATFORM');
IF @Platform IS NOT NULL AND NOT EXISTS (SELECT 1 FROM Core.Menu WHERE Code = 'PLT_LANGUAGES')
BEGIN
    INSERT INTO Core.Menu (Code, Label, ParentMenuId, Route, Icon, SortOrder)
    VALUES ('PLT_LANGUAGES', N'Languages', @Platform, N'/system/languages', 'language', 35);
    INSERT INTO Core.MenuPermission (MenuId, PermissionCode) VALUES (SCOPE_IDENTITY(), N'System.Translations.Manage');
END;

INSERT INTO Core.ProductMenu (ProductId, MenuId)
SELECT p.ProductId, m.MenuId
FROM Core.Product p
JOIN Core.Menu m ON m.Code = 'PLT_LANGUAGES'
WHERE p.Code = 'CORE'
  AND NOT EXISTS (SELECT 1 FROM Core.ProductMenu x WHERE x.ProductId = p.ProductId AND x.MenuId = m.MenuId);
