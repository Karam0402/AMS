/*
  The asset form's dropdowns come from the Application Master lists, so the Asset management product brings those
  master menus with it: an organisation with Asset management alone can still keep the lists its asset form uses.
  (The CORE product keeps them too, through the Administration section.)
*/
INSERT INTO Core.ProductMenu (ProductId, MenuId)
SELECT p.ProductId, m.MenuId
FROM Core.Product p
JOIN Core.Menu m ON m.Code IN ('ADM_LOCATIONS', 'ADM_DEPARTMENTS', 'ADM_CATEGORIES', 'ADM_STATUSES', 'ADM_VENDORS',
                               'ADM_BRANDS', 'ADM_MODELS', 'ADM_CONDITIONS')
WHERE p.Code = 'ASSET'
  AND NOT EXISTS (SELECT 1 FROM Core.ProductMenu x WHERE x.ProductId = p.ProductId AND x.MenuId = m.MenuId);
GO
