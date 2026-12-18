/* Every menu option, for the Menus screen: parent, permissions and products as comma lists. SYSTEM organisation only. */
CREATE OR ALTER PROCEDURE Core.usp_Menu_List
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF NOT EXISTS (SELECT 1 FROM Core.Tenant WHERE TenantId = @TenantId AND Code = N'SYSTEM')
        THROW 53151, 'SYSTEM_ONLY|Only the SYSTEM organisation can manage menus and products.', 1;

    SELECT m.Code, p.Code AS ParentCode, p.Label AS ParentLabel, m.Label, m.Route, m.Icon, m.SortOrder, m.ExactMatch, m.IsActive,
           (SELECT STRING_AGG(mp.PermissionCode, N',') WITHIN GROUP (ORDER BY mp.PermissionCode) FROM Core.MenuPermission mp WHERE mp.MenuId = m.MenuId) AS Permissions,
           (SELECT STRING_AGG(CAST(pr.Code AS NVARCHAR(MAX)), N',') WITHIN GROUP (ORDER BY pr.SortOrder) FROM Core.ProductMenu pm JOIN Core.Product pr ON pr.ProductId = pm.ProductId WHERE pm.MenuId = m.MenuId) AS Products,
           COALESCE(mu.DisplayName, cu.DisplayName) AS ChangedBy, COALESCE(m.ModifiedAt, m.CreatedAt) AS ChangedAt, m.RowVer
    FROM Core.Menu m
    LEFT JOIN Core.Menu p ON p.MenuId = m.ParentMenuId
    LEFT JOIN Security.UserAccount mu ON mu.UserId = m.ModifiedBy
    LEFT JOIN Security.UserAccount cu ON cu.UserId = m.CreatedBy
    ORDER BY m.SortOrder, m.Label;
END;
GO
