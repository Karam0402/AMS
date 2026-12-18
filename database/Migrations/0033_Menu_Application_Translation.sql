/*
  Administration › Application Translation: a menu group that holds the Translation Manager (Translations).
  The group and its page are mapped to the CORE product.
*/

DECLARE @Admin INT = (SELECT MenuId FROM Core.Menu WHERE Code = 'ADMIN');
IF @Admin IS NOT NULL AND NOT EXISTS (SELECT 1 FROM Core.Menu WHERE Code = 'ADM_APP_TRANSLATION')
BEGIN
    INSERT INTO Core.Menu (Code, Label, ParentMenuId, Route, Icon, SortOrder)
    VALUES ('ADM_APP_TRANSLATION', N'Application Translation', @Admin, N'/admin/app-translation', 'language', 60);
    INSERT INTO Core.MenuPermission (MenuId, PermissionCode) VALUES (SCOPE_IDENTITY(), N'Platform.Translations.Manage');
END;

DECLARE @Group INT = (SELECT MenuId FROM Core.Menu WHERE Code = 'ADM_APP_TRANSLATION');
UPDATE Core.Menu SET ParentMenuId = @Group, SortOrder = 10, ModifiedAt = SYSUTCDATETIME()
WHERE Code = 'ADM_TRANSLATIONS' AND @Group IS NOT NULL;

INSERT INTO Core.ProductMenu (ProductId, MenuId)
SELECT p.ProductId, m.MenuId
FROM Core.Product p
JOIN Core.Menu m ON m.Code IN ('ADM_APP_TRANSLATION', 'ADM_TRANSLATIONS')
WHERE p.Code = 'CORE'
  AND NOT EXISTS (SELECT 1 FROM Core.ProductMenu x WHERE x.ProductId = p.ProductId AND x.MenuId = m.MenuId);

