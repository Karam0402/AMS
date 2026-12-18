/* Conditions (Core.Condition), with how many assets are in each and the last change, in display order. */
CREATE OR ALTER PROCEDURE Core.usp_Condition_List
    @IncludeInactive BIT = 0,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    EXEC Core.usp_Condition_EnsureDefaults @TenantId = @TenantId, @UserId = @UserId;

    SELECT c.Code, c.Name, c.Description, c.IsDamaged, c.SortOrder, c.IsActive,
           (SELECT COUNT(*) FROM Asset.Asset a WHERE a.TenantId = @TenantId AND a.Condition = c.Code AND a.IsDeleted = 0) AS AssetCount,
           COALESCE(mu.DisplayName, cu.DisplayName) AS ChangedBy, COALESCE(c.ModifiedAt, c.CreatedAt) AS ChangedAt, c.RowVer
    FROM Core.Condition c
    LEFT JOIN Security.UserAccount mu ON mu.UserId = c.ModifiedBy
    LEFT JOIN Security.UserAccount cu ON cu.UserId = c.CreatedBy
    WHERE c.TenantId = @TenantId AND (@IncludeInactive = 1 OR c.IsActive = 1)
    ORDER BY c.SortOrder, c.Name, c.Code;
END;
GO
