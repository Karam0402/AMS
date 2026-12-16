/* All asset categories of the caller's tenant, as a flat list with parent code and depth, plus asset counts. */
CREATE OR ALTER PROCEDURE Asset.usp_Category_List
    @IncludeInactive BIT = 0,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT c.Code, c.Name, p.Code AS ParentCode, c.Depth, c.UsefulLifeMonths, c.Description, c.IsActive,
           (SELECT COUNT_BIG(*) FROM Asset.Asset a WHERE a.TenantId = @TenantId AND a.CategoryId = c.CategoryId AND a.IsDeleted = 0) AS AssetCount,
           c.RowVer
    FROM Asset.Category c
    LEFT JOIN Asset.Category p ON p.CategoryId = c.ParentCategoryId
    WHERE c.TenantId = @TenantId AND (@IncludeInactive = 1 OR c.IsActive = 1)
    ORDER BY c.Depth, c.Name;
END;
GO
