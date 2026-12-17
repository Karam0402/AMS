/* Brands (Core.Brand), with how many models each has and the last change, name order. */
CREATE OR ALTER PROCEDURE Core.usp_Brand_List
    @IncludeInactive BIT = 0,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT b.Code, b.Name, b.Description, b.Website, b.IsActive,
           (SELECT COUNT(*) FROM Core.Model m WHERE m.TenantId = @TenantId AND m.BrandId = b.BrandId) AS ModelCount,
           COALESCE(mu.DisplayName, cu.DisplayName) AS ChangedBy, COALESCE(b.ModifiedAt, b.CreatedAt) AS ChangedAt, b.RowVer
    FROM Core.Brand b
    LEFT JOIN Security.UserAccount mu ON mu.UserId = b.ModifiedBy
    LEFT JOIN Security.UserAccount cu ON cu.UserId = b.CreatedBy
    WHERE b.TenantId = @TenantId AND (@IncludeInactive = 1 OR b.IsActive = 1)
    ORDER BY b.Name, b.Code;
END;
GO
