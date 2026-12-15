/* Security schema: users, roles, permissions and refresh tokens. */

CREATE TABLE Security.UserAccount
(
    UserId              BIGINT IDENTITY(1,1) NOT NULL,
    PublicId            UNIQUEIDENTIFIER NOT NULL CONSTRAINT DF_UserAccount_PublicId DEFAULT NEWSEQUENTIALID(),
    TenantId            INT              NOT NULL,
    UserName            NVARCHAR(100)    NOT NULL,
    NormalizedUserName  NVARCHAR(100)    NOT NULL,
    Email               NVARCHAR(256)    NULL,
    DisplayName         NVARCHAR(200)    NOT NULL,
    PasswordHash        NVARCHAR(500)    NULL,
    IsActive            BIT              NOT NULL CONSTRAINT DF_UserAccount_IsActive DEFAULT 1,
    AccessFailedCount   INT              NOT NULL CONSTRAINT DF_UserAccount_AccessFailedCount DEFAULT 0,
    LockoutEndUtc       DATETIME2(3)     NULL,
    LastLoginAt         DATETIME2(3)     NULL,
    SecurityStamp       UNIQUEIDENTIFIER NOT NULL CONSTRAINT DF_UserAccount_SecurityStamp DEFAULT NEWID(),
    IsDeleted           BIT              NOT NULL CONSTRAINT DF_UserAccount_IsDeleted DEFAULT 0,
    CreatedBy           BIGINT           NULL,
    CreatedAt           DATETIME2(3)     NOT NULL CONSTRAINT DF_UserAccount_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy          BIGINT           NULL,
    ModifiedAt          DATETIME2(3)     NULL,
    RowVer              ROWVERSION       NOT NULL,
    CONSTRAINT PK_UserAccount PRIMARY KEY CLUSTERED (UserId),
    CONSTRAINT FK_UserAccount_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT UQ_UserAccount_Tenant_UserName UNIQUE (TenantId, NormalizedUserName),
    CONSTRAINT UQ_UserAccount_PublicId UNIQUE (PublicId),
    CONSTRAINT CK_UserAccount_AccessFailedCount CHECK (AccessFailedCount >= 0)
);
GO

CREATE TABLE Security.Role
(
    RoleId           INT IDENTITY(1,1) NOT NULL,
    TenantId         INT            NOT NULL,
    Code             NVARCHAR(50)   NOT NULL,
    Name             NVARCHAR(100)  NOT NULL,
    Description      NVARCHAR(500)  NULL,
    IsAdministrator  BIT            NOT NULL CONSTRAINT DF_Role_IsAdministrator DEFAULT 0, -- holds every permission
    IsSystem         BIT            NOT NULL CONSTRAINT DF_Role_IsSystem DEFAULT 0,        -- cannot be deleted
    IsDeleted        BIT            NOT NULL CONSTRAINT DF_Role_IsDeleted DEFAULT 0,
    CreatedBy        BIGINT         NULL,
    CreatedAt        DATETIME2(3)   NOT NULL CONSTRAINT DF_Role_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy       BIGINT         NULL,
    ModifiedAt       DATETIME2(3)   NULL,
    RowVer           ROWVERSION     NOT NULL,
    CONSTRAINT PK_Role PRIMARY KEY CLUSTERED (RoleId),
    CONSTRAINT FK_Role_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT UQ_Role_Tenant_Code UNIQUE (TenantId, Code)
);
GO

/* Permission catalogue is global (shipped with the product); roles grant permissions per tenant. */
CREATE TABLE Security.Permission
(
    PermissionId  INT IDENTITY(1,1) NOT NULL,
    Code          NVARCHAR(150) NOT NULL,  -- Module.Resource.Action
    Module        NVARCHAR(50)  NOT NULL,
    Description   NVARCHAR(500) NOT NULL,
    IsActive      BIT           NOT NULL CONSTRAINT DF_Permission_IsActive DEFAULT 1,
    CONSTRAINT PK_Permission PRIMARY KEY CLUSTERED (PermissionId),
    CONSTRAINT UQ_Permission_Code UNIQUE (Code),
    CONSTRAINT CK_Permission_Code CHECK (Code LIKE N'%_.%_.%_')
);
GO

CREATE TABLE Security.RolePermission
(
    TenantId      INT          NOT NULL,
    RoleId        INT          NOT NULL,
    PermissionId  INT          NOT NULL,
    CreatedBy     BIGINT       NULL,
    CreatedAt     DATETIME2(3) NOT NULL CONSTRAINT DF_RolePermission_CreatedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_RolePermission PRIMARY KEY CLUSTERED (RoleId, PermissionId),
    CONSTRAINT FK_RolePermission_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_RolePermission_Role FOREIGN KEY (RoleId) REFERENCES Security.Role (RoleId),
    CONSTRAINT FK_RolePermission_Permission FOREIGN KEY (PermissionId) REFERENCES Security.Permission (PermissionId)
);
GO

CREATE TABLE Security.UserRole
(
    TenantId   INT          NOT NULL,
    UserId     BIGINT       NOT NULL,
    RoleId     INT          NOT NULL,
    CreatedBy  BIGINT       NULL,
    CreatedAt  DATETIME2(3) NOT NULL CONSTRAINT DF_UserRole_CreatedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_UserRole PRIMARY KEY CLUSTERED (UserId, RoleId),
    CONSTRAINT FK_UserRole_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_UserRole_User FOREIGN KEY (UserId) REFERENCES Security.UserAccount (UserId),
    CONSTRAINT FK_UserRole_Role FOREIGN KEY (RoleId) REFERENCES Security.Role (RoleId)
);
GO
CREATE INDEX IX_UserRole_Role ON Security.UserRole (RoleId);
GO

/* Refresh tokens are stored as SHA-256 hashes only. Tokens in one login chain share a FamilyId. */
CREATE TABLE Security.RefreshToken
(
    RefreshTokenId     BIGINT IDENTITY(1,1) NOT NULL,
    TenantId           INT              NOT NULL,
    UserId             BIGINT           NOT NULL,
    TokenHash          BINARY(32)       NOT NULL,
    FamilyId           UNIQUEIDENTIFIER NOT NULL,
    ExpiresAt          DATETIME2(3)     NOT NULL,
    CreatedAt          DATETIME2(3)     NOT NULL CONSTRAINT DF_RefreshToken_CreatedAt DEFAULT SYSUTCDATETIME(),
    CreatedByIp        VARCHAR(64)      NULL,
    RevokedAt          DATETIME2(3)     NULL,
    RevokedReason      VARCHAR(30)      NULL,  -- Rotated, Logout, ReuseDetected, Admin
    ReplacedByTokenId  BIGINT           NULL,
    CONSTRAINT PK_RefreshToken PRIMARY KEY CLUSTERED (RefreshTokenId),
    CONSTRAINT FK_RefreshToken_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_RefreshToken_User FOREIGN KEY (UserId) REFERENCES Security.UserAccount (UserId),
    CONSTRAINT UQ_RefreshToken_TokenHash UNIQUE (TokenHash),
    CONSTRAINT CK_RefreshToken_Expiry CHECK (ExpiresAt > CreatedAt)
);
GO
CREATE INDEX IX_RefreshToken_Family ON Security.RefreshToken (FamilyId) INCLUDE (RevokedAt);
GO
