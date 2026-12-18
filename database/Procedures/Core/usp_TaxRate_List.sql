/* Tax rates (Core.TaxRate) with their group and the last change, name order. */
CREATE OR ALTER PROCEDURE Core.usp_TaxRate_List
    @IncludeInactive BIT = 0,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT r.Code, r.Name, r.RatePercent, g.Code AS TaxGroupCode, g.Name AS TaxGroupName, r.IsActive,
           COALESCE(mu.DisplayName, cu.DisplayName) AS ChangedBy, COALESCE(r.ModifiedAt, r.CreatedAt) AS ChangedAt, r.RowVer
    FROM Core.TaxRate r
    JOIN Core.TaxGroup g ON g.TaxGroupId = r.TaxGroupId
    LEFT JOIN Security.UserAccount mu ON mu.UserId = r.ModifiedBy
    LEFT JOIN Security.UserAccount cu ON cu.UserId = r.CreatedBy
    WHERE r.TenantId = @TenantId AND (@IncludeInactive = 1 OR r.IsActive = 1)
    ORDER BY r.Name, r.Code;
END;
GO
