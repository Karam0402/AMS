/* Tax groups (Core.TaxGroup), with how many rates each has and the last change, name order. */
CREATE OR ALTER PROCEDURE Core.usp_TaxGroup_List
    @IncludeInactive BIT = 0,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT g.Code, g.Name, g.IsActive,
           (SELECT COUNT(*) FROM Core.TaxRate r WHERE r.TenantId = @TenantId AND r.TaxGroupId = g.TaxGroupId) AS RateCount,
           COALESCE(mu.DisplayName, cu.DisplayName) AS ChangedBy, COALESCE(g.ModifiedAt, g.CreatedAt) AS ChangedAt, g.RowVer
    FROM Core.TaxGroup g
    LEFT JOIN Security.UserAccount mu ON mu.UserId = g.ModifiedBy
    LEFT JOIN Security.UserAccount cu ON cu.UserId = g.CreatedBy
    WHERE g.TenantId = @TenantId AND (@IncludeInactive = 1 OR g.IsActive = 1)
    ORDER BY g.Name, g.Code;
END;
GO
