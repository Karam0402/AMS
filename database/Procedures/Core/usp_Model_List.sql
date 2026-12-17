/* Asset models (Core.Model), with their brand, category, asset count and last change, name order. */
CREATE OR ALTER PROCEDURE Core.usp_Model_List
    @IncludeInactive BIT = 0,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT m.Code, m.Name, br.Code AS BrandCode, br.Name AS BrandName, c.Code AS CategoryCode, c.Name AS CategoryName, m.ModelNumber, m.Description, m.IsActive,
           COALESCE(mu.DisplayName, cu.DisplayName) AS ChangedBy, COALESCE(m.ModifiedAt, m.CreatedAt) AS ChangedAt, m.RowVer
    FROM Core.Model m
    LEFT JOIN Core.Brand br ON br.BrandId = m.BrandId
    LEFT JOIN Core.Category c ON c.CategoryId = m.CategoryId
    LEFT JOIN Security.UserAccount mu ON mu.UserId = m.ModifiedBy
    LEFT JOIN Security.UserAccount cu ON cu.UserId = m.CreatedBy
    WHERE m.TenantId = @TenantId AND (@IncludeInactive = 1 OR m.IsActive = 1)
    ORDER BY m.Name, m.Code;
END;
GO
