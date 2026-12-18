/*
  One role. Result 1: the role. Result 2: the permissions it was given one by one, on top of its product levels.
  Result 3: its users. Result 4: its level in each product (1 View, 2 Use, 3 Manage, 4 Full).
*/
CREATE OR ALTER PROCEDURE Security.usp_Role_Get
    @RoleCode       NVARCHAR(50),
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @RoleId INT = (SELECT RoleId FROM Security.Role WHERE TenantId = @TenantId AND Code = @RoleCode AND IsDeleted = 0);
    IF @RoleId IS NULL
        THROW 51102, 'ROLE_NOT_FOUND|The role was not found.', 1;

    SELECT r.Code, r.Name, r.Description, r.IsAdministrator, r.IsSystem, r.RowVer
    FROM Security.Role AS r WHERE r.RoleId = @RoleId;

    SELECT p.Code FROM Security.RolePermission AS rp JOIN Security.Permission AS p ON p.PermissionId = rp.PermissionId
    WHERE rp.RoleId = @RoleId
      AND NOT EXISTS (SELECT 1 FROM Security.RoleProduct AS x
                      JOIN Core.ProductPermission AS pp ON pp.ProductId = x.ProductId AND pp.Level <= x.Level
                      WHERE x.RoleId = @RoleId AND pp.PermissionCode = p.Code)
    ORDER BY p.Code;

    SELECT u.PublicId, u.UserName, u.DisplayName, u.IsActive
    FROM Security.UserRole AS ur JOIN Security.UserAccount AS u ON u.UserId = ur.UserId AND u.IsDeleted = 0
    WHERE ur.RoleId = @RoleId ORDER BY u.UserName;

    SELECT pr.Code AS ProductCode, x.Level
    FROM Security.RoleProduct AS x JOIN Core.Product AS pr ON pr.ProductId = x.ProductId
    WHERE x.RoleId = @RoleId ORDER BY pr.SortOrder;
END;
GO
