/*
  Roles are built from products and an access level, not from single permissions.
  - Core.ProductPermission: the permissions a product gives, each at the lowest level that includes it
    (1 View, 2 Use, 3 Manage, 4 Full). A level gives every permission of that level and the levels below it.
    A permission can belong to more than one product (the Asset product brings the masters its form needs).
  - Security.RoleProduct: the level a role has in each product. Security.RolePermission now holds only the
    permissions a role was given one by one ("Customise") on top of its levels.
  - Security.fn_RolePermissionIds: a role's effective permissions: its levels in the products the organisation
    has today, plus its single permissions. A permission added to a product level reaches every role at that level.
  A user's access is the union of their roles, so for each product the highest level wins.
  Existing roles get, for each product, the highest level their permissions fully cover; the permissions those
  levels give are then removed from RolePermission, so nobody gains or loses access.
*/
CREATE TABLE Core.ProductPermission
(
    ProductId       INT           NOT NULL,
    PermissionCode  NVARCHAR(150) NOT NULL,
    Level           TINYINT       NOT NULL,
    CONSTRAINT PK_ProductPermission PRIMARY KEY CLUSTERED (ProductId, PermissionCode),
    CONSTRAINT FK_ProductPermission_Product FOREIGN KEY (ProductId) REFERENCES Core.Product (ProductId) ON DELETE CASCADE,
    CONSTRAINT FK_ProductPermission_Permission FOREIGN KEY (PermissionCode) REFERENCES Security.Permission (Code),
    CONSTRAINT CK_ProductPermission_Level CHECK (Level BETWEEN 1 AND 4)
);
GO

CREATE TABLE Security.RoleProduct
(
    TenantId   INT          NOT NULL,
    RoleId     INT          NOT NULL,
    ProductId  INT          NOT NULL,
    Level      TINYINT      NOT NULL,
    CreatedBy  BIGINT       NULL,
    CreatedAt  DATETIME2(3) NOT NULL CONSTRAINT DF_RoleProduct_CreatedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_RoleProduct PRIMARY KEY CLUSTERED (RoleId, ProductId),
    CONSTRAINT FK_RoleProduct_Role FOREIGN KEY (RoleId) REFERENCES Security.Role (RoleId),
    CONSTRAINT FK_RoleProduct_Product FOREIGN KEY (ProductId) REFERENCES Core.Product (ProductId),
    CONSTRAINT CK_RoleProduct_Level CHECK (Level BETWEEN 1 AND 4)
);
CREATE INDEX IX_RoleProduct_Tenant ON Security.RoleProduct (TenantId, RoleId);
GO

ALTER SECURITY POLICY Security.TenantIsolationPolicy
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Security.RoleProduct,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Security.RoleProduct;
GO

INSERT INTO Core.ProductPermission (ProductId, PermissionCode, Level)
SELECT p.ProductId, v.PermissionCode, v.Level
FROM (VALUES
    -- Asset management: the masters its form dropdowns use come with it.
    ('ASSET', N'Asset.Assets.Read', 1),
    ('ASSET', N'Platform.Organization.Read', 1),
    ('ASSET', N'Asset.Assets.Move', 2),
    ('ASSET', N'Asset.Assets.Manage', 3),
    ('ASSET', N'Asset.Masters.Manage', 3),
    ('ASSET', N'Platform.Organization.Manage', 3),
    ('ASSET', N'Asset.Assets.Dispose', 4),
    -- Maintenance
    ('MAINTENANCE', N'Maintenance.WorkOrders.Read', 1),
    ('MAINTENANCE', N'Asset.Assets.Read', 1),
    ('MAINTENANCE', N'Maintenance.WorkOrders.Execute', 2),
    ('MAINTENANCE', N'Maintenance.WorkOrders.Manage', 3),
    ('MAINTENANCE', N'Maintenance.Plans.Manage', 3),
    -- Help desk
    ('HELPDESK', N'Ticket.Tickets.Raise', 1),
    ('HELPDESK', N'Ticket.Tickets.Read', 2),
    ('HELPDESK', N'Ticket.Tickets.Work', 2),
    ('HELPDESK', N'Ticket.Settings.Manage', 3),
    -- Asset audit
    ('AUDIT', N'Audit.Campaigns.Read', 1),
    ('AUDIT', N'Asset.Assets.Read', 1),
    ('AUDIT', N'Audit.Campaigns.Conduct', 2),
    ('AUDIT', N'Audit.Campaigns.Manage', 3),
    ('AUDIT', N'Audit.Campaigns.Approve', 4),
    -- Reports
    ('REPORTS', N'Reporting.Reports.View', 1),
    -- Core: administration, configuration and logs
    ('CORE', N'Platform.Organization.Read', 1),
    ('CORE', N'Platform.Users.Read', 1),
    ('CORE', N'Platform.Roles.Read', 1),
    ('CORE', N'Configuration.Forms.View', 1),
    ('CORE', N'Platform.Audit.Read', 2),
    ('CORE', N'Platform.Logs.Read', 2),
    ('CORE', N'Platform.Organization.Manage', 3),
    ('CORE', N'Platform.Users.Manage', 3),
    ('CORE', N'Configuration.Lookups.Manage', 3),
    ('CORE', N'Configuration.Forms.Design', 3),
    ('CORE', N'Platform.Translations.Manage', 3),
    ('CORE', N'Platform.Logs.Export', 3),
    ('CORE', N'Platform.Roles.Manage', 4),
    ('CORE', N'Platform.Sessions.Manage', 4),
    ('CORE', N'Platform.Tenant.Manage', 4),
    ('CORE', N'Configuration.Forms.Publish', 4),
    ('CORE', N'Configuration.Api.Manage', 4)
) AS v (ProductCode, PermissionCode, Level)
JOIN Core.Product AS p ON p.Code = v.ProductCode
JOIN Security.Permission AS perm ON perm.Code = v.PermissionCode
WHERE NOT EXISTS (SELECT 1 FROM Core.ProductPermission AS x WHERE x.ProductId = p.ProductId AND x.PermissionCode = v.PermissionCode);
GO

-- Existing roles: for each product, the highest level (that adds something) whose permissions the role fully holds.
DECLARE @T INT;
DECLARE tenants CURSOR LOCAL FAST_FORWARD FOR SELECT TenantId FROM Core.Tenant;
OPEN tenants;
FETCH NEXT FROM tenants INTO @T;
WHILE @@FETCH_STATUS = 0
BEGIN
    EXEC sys.sp_set_session_context @key = N'TenantId', @value = @T;

    INSERT INTO Security.RoleProduct (TenantId, RoleId, ProductId, Level)
    SELECT @T, r.RoleId, lv.ProductId, MAX(lv.Level)
    FROM Security.Role AS r
    CROSS JOIN (SELECT DISTINCT ProductId, Level FROM Core.ProductPermission) AS lv
    WHERE r.TenantId = @T AND r.IsDeleted = 0 AND r.IsAdministrator = 0
      AND NOT EXISTS (
          SELECT 1 FROM Core.ProductPermission AS pp
          JOIN Security.Permission AS p ON p.Code = pp.PermissionCode
          WHERE pp.ProductId = lv.ProductId AND pp.Level <= lv.Level
            AND NOT EXISTS (SELECT 1 FROM Security.RolePermission AS rp WHERE rp.RoleId = r.RoleId AND rp.PermissionId = p.PermissionId))
      AND NOT EXISTS (SELECT 1 FROM Security.RoleProduct AS x WHERE x.RoleId = r.RoleId AND x.ProductId = lv.ProductId)
    GROUP BY r.RoleId, lv.ProductId;

    DELETE rp FROM Security.RolePermission AS rp
    JOIN Security.Permission AS p ON p.PermissionId = rp.PermissionId
    WHERE rp.TenantId = @T AND EXISTS (
        SELECT 1 FROM Security.RoleProduct AS x
        JOIN Core.ProductPermission AS pp ON pp.ProductId = x.ProductId AND pp.Level <= x.Level
        WHERE x.RoleId = rp.RoleId AND pp.PermissionCode = p.Code);

    FETCH NEXT FROM tenants INTO @T;
END;
CLOSE tenants;
DEALLOCATE tenants;
EXEC sys.sp_set_session_context @key = N'TenantId', @value = NULL;
GO

CREATE OR ALTER FUNCTION Security.fn_RolePermissionIds (@RoleId INT)
RETURNS TABLE
AS RETURN
    SELECT rp.PermissionId
    FROM Security.RolePermission AS rp
    WHERE rp.RoleId = @RoleId
    UNION
    SELECT p.PermissionId
    FROM Security.RoleProduct AS x
    JOIN Core.Product AS pr ON pr.ProductId = x.ProductId AND pr.IsActive = 1
    JOIN Core.TenantProduct AS tp ON tp.TenantId = x.TenantId AND tp.ProductId = x.ProductId
         AND (tp.ValidFrom IS NULL OR tp.ValidFrom <= CAST(SYSUTCDATETIME() AS DATE))
         AND (tp.ValidTo IS NULL OR tp.ValidTo >= CAST(SYSUTCDATETIME() AS DATE))
    JOIN Core.ProductPermission AS pp ON pp.ProductId = x.ProductId AND pp.Level <= x.Level
    JOIN Security.Permission AS p ON p.Code = pp.PermissionCode
    WHERE x.RoleId = @RoleId;
GO
