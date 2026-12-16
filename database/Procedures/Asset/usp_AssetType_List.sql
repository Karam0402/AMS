/* Asset types of the caller's tenant with their category and linked custom-field form. */
CREATE OR ALTER PROCEDURE Asset.usp_AssetType_List
    @IncludeInactive BIT = 0,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT t.Code, t.Name, c.Code AS CategoryCode, c.Name AS CategoryName, t.FormCode, t.Description, t.IsActive,
           (SELECT COUNT_BIG(*) FROM Asset.Asset a WHERE a.TenantId = @TenantId AND a.AssetTypeId = t.AssetTypeId AND a.IsDeleted = 0) AS AssetCount,
           t.RowVer
    FROM Asset.AssetType t
    INNER JOIN Asset.Category c ON c.CategoryId = t.CategoryId
    WHERE t.TenantId = @TenantId AND (@IncludeInactive = 1 OR t.IsActive = 1)
    ORDER BY c.Name, t.Name;
END;
GO
