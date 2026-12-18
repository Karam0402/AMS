/*
  Menus come from the database.
  - Core.Product: what an organisation can buy (one per module).
  - Core.Menu: every menu option. ParentMenuId gives the hierarchy: a top-level row is a sidebar section
    (QUICK is the Quick links section), below it pages and groups of pages.
  - Core.MenuPermission: the user sees a menu when they hold any of its permissions (none = everyone).
  - Core.ProductMenu: the menus of each product. Mapping a section maps everything below it.
  - Core.TenantProduct: the products each organisation has, optionally between two dates.
  These are a platform-level catalogue like Security.Permission: no row-level security. Core.TenantProduct has a
  TenantId but, like Core.Tenant, is read only for the connection's own tenant inside the procedures and written
  only by the SYSTEM organisation (permission System.Menus.Manage).
  Seeded with the menus the web app had, and every organisation gets every product, so nothing disappears.
*/
CREATE TABLE Core.Product
(
    ProductId    INT IDENTITY(1,1) NOT NULL,
    Code         VARCHAR(50)    NOT NULL,
    Name         NVARCHAR(100)  NOT NULL,
    Description  NVARCHAR(500)  NULL,
    SortOrder    INT            NOT NULL CONSTRAINT DF_Product_SortOrder DEFAULT 0,
    IsActive     BIT            NOT NULL CONSTRAINT DF_Product_IsActive DEFAULT 1,
    CreatedBy    BIGINT         NULL,
    CreatedAt    DATETIME2(3)   NOT NULL CONSTRAINT DF_Product_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy   BIGINT         NULL,
    ModifiedAt   DATETIME2(3)   NULL,
    RowVer       ROWVERSION     NOT NULL,
    CONSTRAINT PK_Product PRIMARY KEY CLUSTERED (ProductId),
    CONSTRAINT UQ_Product_Code UNIQUE (Code)
);
GO
CREATE TABLE Core.Menu
(
    MenuId        INT IDENTITY(1,1) NOT NULL,
    Code          VARCHAR(50)    NOT NULL,
    Label         NVARCHAR(100)  NOT NULL,
    ParentMenuId  INT            NULL,
    Route         NVARCHAR(200)  NULL,
    Icon          VARCHAR(50)    NULL,
    SortOrder     INT            NOT NULL CONSTRAINT DF_Menu_SortOrder DEFAULT 0,
    ExactMatch    BIT            NOT NULL CONSTRAINT DF_Menu_ExactMatch DEFAULT 0,
    IsActive      BIT            NOT NULL CONSTRAINT DF_Menu_IsActive DEFAULT 1,
    CreatedBy     BIGINT         NULL,
    CreatedAt     DATETIME2(3)   NOT NULL CONSTRAINT DF_Menu_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy    BIGINT         NULL,
    ModifiedAt    DATETIME2(3)   NULL,
    RowVer        ROWVERSION     NOT NULL,
    CONSTRAINT PK_Menu PRIMARY KEY CLUSTERED (MenuId),
    CONSTRAINT UQ_Menu_Code UNIQUE (Code),
    CONSTRAINT FK_Menu_Parent FOREIGN KEY (ParentMenuId) REFERENCES Core.Menu (MenuId),
    CONSTRAINT CK_Menu_Parent CHECK (ParentMenuId IS NULL OR ParentMenuId <> MenuId),
    CONSTRAINT CK_Menu_Route CHECK (Route IS NULL OR Route LIKE N'/%')
);
GO
CREATE INDEX IX_Menu_Parent ON Core.Menu (ParentMenuId, SortOrder);
GO
CREATE TABLE Core.MenuPermission
(
    MenuId          INT            NOT NULL,
    PermissionCode  NVARCHAR(150)  NOT NULL,
    CONSTRAINT PK_MenuPermission PRIMARY KEY CLUSTERED (MenuId, PermissionCode),
    CONSTRAINT FK_MenuPermission_Menu FOREIGN KEY (MenuId) REFERENCES Core.Menu (MenuId) ON DELETE CASCADE,
    CONSTRAINT FK_MenuPermission_Permission FOREIGN KEY (PermissionCode) REFERENCES Security.Permission (Code)
);
GO
CREATE TABLE Core.ProductMenu
(
    ProductId  INT NOT NULL,
    MenuId     INT NOT NULL,
    CONSTRAINT PK_ProductMenu PRIMARY KEY CLUSTERED (ProductId, MenuId),
    CONSTRAINT FK_ProductMenu_Product FOREIGN KEY (ProductId) REFERENCES Core.Product (ProductId) ON DELETE CASCADE,
    CONSTRAINT FK_ProductMenu_Menu FOREIGN KEY (MenuId) REFERENCES Core.Menu (MenuId) ON DELETE CASCADE
);
GO
CREATE INDEX IX_ProductMenu_Menu ON Core.ProductMenu (MenuId);
GO
CREATE TABLE Core.TenantProduct
(
    TenantId   INT            NOT NULL,
    ProductId  INT            NOT NULL,
    ValidFrom  DATE           NULL,
    ValidTo    DATE           NULL,
    CreatedBy  BIGINT         NULL,
    CreatedAt  DATETIME2(3)   NOT NULL CONSTRAINT DF_TenantProduct_CreatedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_TenantProduct PRIMARY KEY CLUSTERED (TenantId, ProductId),
    CONSTRAINT FK_TenantProduct_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_TenantProduct_Product FOREIGN KEY (ProductId) REFERENCES Core.Product (ProductId) ON DELETE CASCADE,
    CONSTRAINT CK_TenantProduct_Dates CHECK (ValidFrom IS NULL OR ValidTo IS NULL OR ValidTo >= ValidFrom)
);
GO

/* Who maintains menus and products: the SYSTEM organisation only (System.* permissions exist only there). */
IF NOT EXISTS (SELECT 1 FROM Security.Permission WHERE Code = N'System.Menus.Manage')
    INSERT INTO Security.Permission (Code, Module, Description)
    VALUES (N'System.Menus.Manage', N'System', N'Maintain menus and products, and which products each organisation has (SYSTEM tenant only)');
GO

/* Products: one per module. */
INSERT INTO Core.Product (Code, Name, Description, SortOrder)
VALUES ('CORE',        N'Core',                 N'Configuration, administration, logs and the platform pages.', 10),
       ('ASSET',       N'Asset management',     N'The asset register.', 20),
       ('MAINTENANCE', N'Maintenance',          N'Work orders and maintenance plans.', 30),
       ('HELPDESK',    N'Help desk',            N'Tickets, SLA targets and workflow.', 40),
       ('AUDIT',       N'Asset audit',          N'Audit campaigns and scanning.', 50),
       ('REPORTS',     N'Reports',              N'Dashboard and reports.', 60);
GO

/* The menus the web app had: Code, Parent, Label, Route, Icon, Order, Exact match, Permissions (any of), Product. */
DECLARE @Seed TABLE (Code VARCHAR(50), ParentCode VARCHAR(50), Label NVARCHAR(100), Route NVARCHAR(200), Icon VARCHAR(50),
                     SortOrder INT, ExactMatch BIT, Permissions NVARCHAR(500), ProductCode VARCHAR(50));
INSERT INTO @Seed VALUES
    ('QUICK',               NULL,           N'Quick links',              NULL,                         'star',           0,  0, NULL, NULL),
    ('QUICK_RAISE_TICKET',  'QUICK',        N'Raise a ticket',           N'/tickets?raise=1',          'ticket',         10, 0, N'Ticket.Tickets.Raise,Ticket.Tickets.Work', 'HELPDESK'),
    ('QUICK_DASHBOARD',     'QUICK',        N'Dashboard',                N'/dashboard',                'dashboard',      20, 0, N'Reporting.Reports.View', 'REPORTS'),
    ('QUICK_ASSETS',        'QUICK',        N'Asset register',           N'/assets',                   'laptop',         30, 1, N'Asset.Assets.Read', 'ASSET'),

    ('ASSETS',              NULL,           N'Asset management',         NULL,                         'laptop',         10, 0, NULL, 'ASSET'),
    ('ASSET_REGISTER',      'ASSETS',       N'Asset register',           N'/assets',                   'laptop',         10, 1, N'Asset.Assets.Read', NULL),
    ('ASSET_ADD',           'ASSETS',       N'Add asset',                N'/assets/new',               'laptopPlus',     20, 0, N'Asset.Assets.Manage', NULL),

    ('MAINTENANCE',         NULL,           N'Schedules & maintenance',  NULL,                         'spanner',        20, 0, NULL, 'MAINTENANCE'),
    ('MNT_WORK_ORDERS',     'MAINTENANCE',  N'Work orders',              N'/maintenance/work-orders',  'clipboardCheck', 10, 0, N'Maintenance.WorkOrders.Read,Maintenance.WorkOrders.Manage,Maintenance.WorkOrders.Execute', NULL),
    ('MNT_PLANS',           'MAINTENANCE',  N'Maintenance plans',        N'/maintenance/plans',        'calendar',       20, 0, N'Maintenance.WorkOrders.Read,Maintenance.WorkOrders.Manage,Maintenance.WorkOrders.Execute', NULL),

    ('DESK',                NULL,           N'Help desk',                NULL,                         'help',           30, 0, NULL, 'HELPDESK'),
    ('DESK_TICKETS',        'DESK',         N'Tickets',                  N'/tickets',                  'ticket',         10, 1, N'Ticket.Tickets.Read,Ticket.Tickets.Work,Ticket.Tickets.Raise', NULL),
    ('DESK_SETTINGS',       'DESK',         N'Desk Settings',            N'/tickets/settings',         'headset',        20, 0, N'Ticket.Settings.Manage', NULL),
    ('DESK_SLA',            'DESK_SETTINGS',N'SLA Targets',              N'/tickets/settings/sla',     'timer',          10, 0, N'Ticket.Settings.Manage', NULL),
    ('DESK_WORKFLOW',       'DESK_SETTINGS',N'Workflow',                 N'/tickets/settings/workflow','workflow',       20, 0, N'Ticket.Settings.Manage', NULL),

    ('AUDIT',               NULL,           N'Asset audit',              NULL,                         'scan',           40, 0, NULL, 'AUDIT'),
    ('AUDIT_CAMPAIGNS',     'AUDIT',        N'Audit campaigns',          N'/audits',                   'scan',           10, 0, N'Audit.Campaigns.Read,Audit.Campaigns.Manage,Audit.Campaigns.Conduct,Audit.Campaigns.Approve', NULL),

    ('REPORTS',             NULL,           N'Reports',                  NULL,                         'report',         50, 0, NULL, 'REPORTS'),
    ('RPT_DASHBOARD',       'REPORTS',      N'Dashboard',                N'/dashboard',                'dashboard',      10, 0, N'Reporting.Reports.View', NULL),
    ('RPT_ALL',             'REPORTS',      N'All reports',              N'/reports',                  'chart',          20, 0, N'Reporting.Reports.View', NULL),

    ('CONFIG',              NULL,           N'Configuration',            NULL,                         'sliders',        60, 0, NULL, 'CORE'),
    ('CFG_APP_SETTING',     'CONFIG',       N'Application setting',      N'/records',                  'appSetting',     10, 0, NULL, NULL),
    ('CFG_FORMS',           'CONFIG',       N'Forms',                    N'/forms',                    'form',           20, 0, N'Configuration.Forms.View', NULL),
    ('CFG_LISTS',           'CONFIG',       N'Dropdown lists',           N'/lists',                    'list',           30, 0, N'Configuration.Forms.View', NULL),

    ('ADMIN',               NULL,           N'Administration',           NULL,                         'shield',         70, 0, NULL, 'CORE'),
    ('ADM_MANAGE_USER',     'ADMIN',        N'Manage User',              N'/admin/manage-user',        'userCog',        10, 0, N'Platform.Users.Read,Platform.Roles.Read', NULL),
    ('ADM_USERS',           'ADM_MANAGE_USER', N'Users',                 N'/admin/users',              'user',           10, 0, N'Platform.Users.Read', NULL),
    ('ADM_ROLES',           'ADM_MANAGE_USER', N'Roles',                 N'/admin/roles',              'key',            20, 0, N'Platform.Roles.Read', NULL),
    ('ADM_MASTERS',         'ADMIN',        N'Application Master',       N'/admin/masters',            'database',       20, 0, N'Platform.Organization.Read', NULL),
    ('ADM_LOCATIONS',       'ADM_MASTERS',  N'Locations',                N'/admin/masters/locations',  'pin',            10, 0, N'Platform.Organization.Read', NULL),
    ('ADM_DEPARTMENTS',     'ADM_MASTERS',  N'Departments',              N'/admin/masters/departments','team',           20, 0, N'Platform.Organization.Read', NULL),
    ('ADM_CATEGORIES',      'ADM_MASTERS',  N'Categories',               N'/admin/masters/categories', 'tag',            30, 0, N'Platform.Organization.Read', NULL),
    ('ADM_STATUSES',        'ADM_MASTERS',  N'Statuses',                 N'/admin/masters/statuses',   'flag',           40, 0, N'Platform.Organization.Read', NULL),
    ('ADM_VENDORS',         'ADM_MASTERS',  N'Vendors',                  N'/admin/masters/vendors',    'truck',          50, 0, N'Platform.Organization.Read', NULL),
    ('ADM_BRANDS',          'ADM_MASTERS',  N'Brands',                   N'/admin/masters/brands',     'award',          60, 0, N'Platform.Organization.Read', NULL),
    ('ADM_MODELS',          'ADM_MASTERS',  N'Models',                   N'/admin/masters/models',     'cube',           70, 0, N'Platform.Organization.Read', NULL),
    ('ADM_CONDITIONS',      'ADM_MASTERS',  N'Conditions',               N'/admin/masters/conditions', 'gauge',          80, 0, N'Platform.Organization.Read', NULL),
    ('ADM_COMPANIES',       'ADM_MASTERS',  N'Companies',                N'/admin/masters/companies',  'building',       90, 0, N'Platform.Organization.Read', NULL),
    ('ADM_TAX',             'ADMIN',        N'Manage Tax',               N'/admin/tax',                'taxSearch',      30, 0, N'Platform.Organization.Read', NULL),
    ('ADM_TAX_RATES',       'ADM_TAX',      N'Tax Rates',                N'/admin/tax/rates',          'percent',        10, 0, N'Platform.Organization.Read', NULL),
    ('ADM_TAX_GROUPS',      'ADM_TAX',      N'Tax Groups',               N'/admin/tax/groups',         'layers',         20, 0, N'Platform.Organization.Read', NULL),
    ('ADM_TEMPLATES',       'ADMIN',        N'Template',                 N'/admin/templates',          'template',       40, 0, N'Platform.Organization.Read', NULL),
    ('ADM_BARCODE',         'ADM_TEMPLATES',N'Barcode Templates',        N'/admin/templates/barcode',  'barcode',        10, 0, N'Platform.Organization.Read', NULL),
    ('ADM_SETTINGS',        'ADMIN',        N'Organisation settings',    N'/admin/settings',           'gear',           50, 0, N'Platform.Tenant.Manage', NULL),

    ('LOGS',                NULL,           N'System logs',              NULL,                         'logs',           80, 0, NULL, 'CORE'),
    ('LOGS_AUDIT',          'LOGS',         N'Logs and audit',           N'/admin/logs',               'logs',           10, 0, N'Platform.Logs.Read,Platform.Audit.Read', NULL),

    ('PLATFORM',            NULL,           N'Platform',                 NULL,                         'building',       90, 0, NULL, 'CORE'),
    ('PLT_TENANTS',         'PLATFORM',     N'Organisations',            N'/system/tenants',           'globe',          10, 0, N'System.Tenants.Manage', NULL),
    ('PLT_MENUS',           'PLATFORM',     N'Menus',                    N'/system/menus',             'list',           20, 0, N'System.Menus.Manage', NULL),
    ('PLT_PRODUCTS',        'PLATFORM',     N'Products',                 N'/system/products',          'cube',           30, 0, N'System.Menus.Manage', NULL);

INSERT INTO Core.Menu (Code, Label, Route, Icon, SortOrder, ExactMatch)
SELECT Code, Label, Route, Icon, SortOrder, ExactMatch FROM @Seed;

UPDATE m SET ParentMenuId = p.MenuId
FROM Core.Menu m
JOIN @Seed s ON s.Code = m.Code
JOIN Core.Menu p ON p.Code = s.ParentCode;

-- Every permission named must exist (the foreign key stops the migration otherwise), so no menu silently opens to everyone.
INSERT INTO Core.MenuPermission (MenuId, PermissionCode)
SELECT m.MenuId, LTRIM(RTRIM(x.value))
FROM @Seed s
JOIN Core.Menu m ON m.Code = s.Code
CROSS APPLY STRING_SPLIT(s.Permissions, N',') x
WHERE s.Permissions IS NOT NULL;

INSERT INTO Core.ProductMenu (ProductId, MenuId)
SELECT p.ProductId, m.MenuId
FROM @Seed s
JOIN Core.Menu m ON m.Code = s.Code
JOIN Core.Product p ON p.Code = s.ProductCode;

/* Every organisation keeps every menu it had. */
INSERT INTO Core.TenantProduct (TenantId, ProductId)
SELECT t.TenantId, p.ProductId FROM Core.Tenant t CROSS JOIN Core.Product p;
GO
