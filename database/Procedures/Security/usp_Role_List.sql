/* Roles of the tenant with the number of users and permissions each holds, and its product levels ("ASSET:2,AUDIT:1"). */
CREATE OR ALTER PROCEDURE Security.usp_Role_List
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT r.Code, r.Name, r.Description, r.IsAdministrator, r.IsSystem,
           (SELECT COUNT(*) FROM Security.UserRole AS ur JOIN Security.UserAccount AS u ON u.UserId = ur.UserId AND u.IsDeleted = 0
            WHERE ur.RoleId = r.RoleId) AS UserCount,
           (SELECT COUNT(*) FROM Security.fn_RolePermissionIds(r.RoleId)) AS PermissionCount,
           (SELECT STRING_AGG(CONCAT(pr.Code, ':', x.Level), ',') WITHIN GROUP (ORDER BY pr.SortOrder)
            FROM Security.RoleProduct AS x JOIN Core.Product AS pr ON pr.ProductId = x.ProductId
            WHERE x.RoleId = r.RoleId) AS ProductLevels
    FROM Security.Role AS r
    WHERE r.TenantId = @TenantId AND r.IsDeleted = 0
    ORDER BY r.IsSystem DESC, r.Name;
END;
GO
