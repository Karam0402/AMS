/*
  Every product, for the Products screen, with its menus (codes, comma list) and the organisations that have it
  (codes, comma list). SYSTEM organisation only.
*/
CREATE OR ALTER PROCEDURE Core.usp_Product_List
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

    SELECT p.Code, p.Name, p.Description, p.SortOrder, p.IsActive,
           (SELECT STRING_AGG(CAST(m.Code AS NVARCHAR(MAX)), N',') WITHIN GROUP (ORDER BY m.Code) FROM Core.ProductMenu pm JOIN Core.Menu m ON m.MenuId = pm.MenuId WHERE pm.ProductId = p.ProductId) AS MenuCodes,
           (SELECT STRING_AGG(CAST(t.Code AS NVARCHAR(MAX)), N',') WITHIN GROUP (ORDER BY t.Code) FROM Core.TenantProduct tp JOIN Core.Tenant t ON t.TenantId = tp.TenantId WHERE tp.ProductId = p.ProductId) AS TenantCodes,
           COALESCE(mu.DisplayName, cu.DisplayName) AS ChangedBy, COALESCE(p.ModifiedAt, p.CreatedAt) AS ChangedAt, p.RowVer
    FROM Core.Product p
    LEFT JOIN Security.UserAccount mu ON mu.UserId = p.ModifiedBy
    LEFT JOIN Security.UserAccount cu ON cu.UserId = p.CreatedBy
    ORDER BY p.SortOrder, p.Name;
END;
GO
