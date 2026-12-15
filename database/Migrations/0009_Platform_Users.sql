/* Phase 3 step 1: user management, password rules, sessions and tenant settings. */

ALTER TABLE Security.UserAccount ADD
    Phone                  NVARCHAR(50)  NULL,
    DepartmentId           INT           NULL,
    LocationId             INT           NULL,
    MustChangePassword     BIT           NOT NULL CONSTRAINT DF_UserAccount_MustChangePassword DEFAULT 0,
    TempPasswordExpiresAt  DATETIME2(3)  NULL,
    PasswordChangedAt      DATETIME2(3)  NULL;
GO
ALTER TABLE Security.UserAccount ADD
    CONSTRAINT FK_UserAccount_Department FOREIGN KEY (DepartmentId) REFERENCES Core.Department (DepartmentId),
    CONSTRAINT FK_UserAccount_Location FOREIGN KEY (LocationId) REFERENCES Core.Location (LocationId);
GO

/* Refresh-token families are sessions: remember the browser that started each one. */
ALTER TABLE Security.RefreshToken ADD UserAgent NVARCHAR(300) NULL;
GO
CREATE INDEX IX_RefreshToken_User ON Security.RefreshToken (UserId, RevokedAt) INCLUDE (FamilyId, ExpiresAt, CreatedAt);
GO

/* Previous password hashes, so a user cannot reuse a recent password. */
CREATE TABLE Security.PasswordHistory
(
    PasswordHistoryId  BIGINT IDENTITY(1,1) NOT NULL,
    TenantId           INT            NOT NULL,
    UserId             BIGINT         NOT NULL,
    PasswordHash       NVARCHAR(500)  NOT NULL,
    CreatedAt          DATETIME2(3)   NOT NULL CONSTRAINT DF_PasswordHistory_CreatedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_PasswordHistory PRIMARY KEY CLUSTERED (PasswordHistoryId),
    CONSTRAINT FK_PasswordHistory_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_PasswordHistory_User FOREIGN KEY (UserId) REFERENCES Security.UserAccount (UserId)
);
GO
CREATE INDEX IX_PasswordHistory_User ON Security.PasswordHistory (UserId, CreatedAt DESC);
GO

/* One row of settings per tenant. Security limits can be raised above the product defaults, never lowered. */
CREATE TABLE Core.TenantSetting
(
    TenantId                  INT            NOT NULL,
    TimeZone                  NVARCHAR(64)   NOT NULL CONSTRAINT DF_TenantSetting_TimeZone DEFAULT N'India Standard Time',
    DateFormat                NVARCHAR(20)   NOT NULL CONSTRAINT DF_TenantSetting_DateFormat DEFAULT N'dd-MM-yyyy',
    CurrencyCode              CHAR(3)        NOT NULL CONSTRAINT DF_TenantSetting_Currency DEFAULT 'INR',
    PasswordMinLength         INT            NOT NULL CONSTRAINT DF_TenantSetting_PwdMin DEFAULT 10,
    PasswordHistoryCount      INT            NOT NULL CONSTRAINT DF_TenantSetting_PwdHistory DEFAULT 5,
    MaxFailedAttempts         INT            NOT NULL CONSTRAINT DF_TenantSetting_MaxFailed DEFAULT 5,
    LockoutMinutes            INT            NOT NULL CONSTRAINT DF_TenantSetting_Lockout DEFAULT 15,
    ApiLogRetentionDays       INT            NOT NULL CONSTRAINT DF_TenantSetting_ApiLogDays DEFAULT 90,
    SecurityLogRetentionDays  INT            NOT NULL CONSTRAINT DF_TenantSetting_SecLogDays DEFAULT 365,
    AuditRetentionDays        INT            NOT NULL CONSTRAINT DF_TenantSetting_AuditDays DEFAULT 2555,
    ModifiedBy                BIGINT         NULL,
    ModifiedAt                DATETIME2(3)   NULL,
    RowVer                    ROWVERSION     NOT NULL,
    CONSTRAINT PK_TenantSetting PRIMARY KEY CLUSTERED (TenantId),
    CONSTRAINT FK_TenantSetting_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT CK_TenantSetting_Password CHECK (PasswordMinLength BETWEEN 10 AND 128 AND PasswordHistoryCount BETWEEN 5 AND 24),
    CONSTRAINT CK_TenantSetting_Lockout CHECK (MaxFailedAttempts BETWEEN 3 AND 5 AND LockoutMinutes BETWEEN 15 AND 1440),
    CONSTRAINT CK_TenantSetting_Retention CHECK (ApiLogRetentionDays BETWEEN 7 AND 3650
        AND SecurityLogRetentionDays BETWEEN 90 AND 3650 AND AuditRetentionDays BETWEEN 365 AND 36500)
);
GO

INSERT INTO Core.TenantSetting (TenantId) SELECT t.TenantId FROM Core.Tenant AS t;
GO

ALTER SECURITY POLICY Security.TenantIsolationPolicy
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Security.PasswordHistory,
    ADD BLOCK  PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Security.PasswordHistory,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.TenantSetting,
    ADD BLOCK  PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.TenantSetting;
GO

MERGE Security.Permission AS target
USING (VALUES
    (N'Platform.Sessions.Manage',      N'Platform', N'See and end other users'' sessions'),
    (N'Platform.Organization.Read',    N'Platform', N'View organisations, departments and locations'),
    (N'Platform.Organization.Manage',  N'Platform', N'Create and edit organisations, departments and locations'),
    (N'System.Tenants.Manage',         N'System',   N'Create, suspend and reactivate customer tenants (SYSTEM tenant only)')
) AS source (Code, Module, Description)
ON target.Code = source.Code
WHEN MATCHED THEN UPDATE SET Module = source.Module, Description = source.Description, IsActive = 1
WHEN NOT MATCHED THEN INSERT (Code, Module, Description) VALUES (source.Code, source.Module, source.Description);
GO
UPDATE Security.Permission SET Description = N'Edit organisation settings: security rules, time zone, currency and log retention'
WHERE Code = N'Platform.Tenant.Manage';
GO

/* A read-only Viewer system role in every existing tenant. New tenants get it from Admin.usp_Bootstrap_Tenant. */
DECLARE @TenantId INT;
DECLARE tenants CURSOR LOCAL FAST_FORWARD FOR SELECT TenantId FROM Core.Tenant;
OPEN tenants;
FETCH NEXT FROM tenants INTO @TenantId;
WHILE @@FETCH_STATUS = 0
BEGIN
    EXEC sys.sp_set_session_context @key = N'TenantId', @value = @TenantId;
    IF NOT EXISTS (SELECT 1 FROM Security.Role WHERE TenantId = @TenantId AND Code = N'VIEWER')
    BEGIN
        INSERT INTO Security.Role (TenantId, Code, Name, Description, IsAdministrator, IsSystem)
        VALUES (@TenantId, N'VIEWER', N'Viewer', N'Read-only access to settings, users and logs.', 0, 1);
        INSERT INTO Security.RolePermission (TenantId, RoleId, PermissionId)
        SELECT @TenantId, SCOPE_IDENTITY(), p.PermissionId
        FROM Security.Permission AS p
        WHERE p.IsActive = 1 AND p.Module = N'Platform' AND (p.Code LIKE N'%.Read' OR p.Code LIKE N'%.View');
    END;
    FETCH NEXT FROM tenants INTO @TenantId;
END;
CLOSE tenants;
DEALLOCATE tenants;
EXEC sys.sp_set_session_context @key = N'TenantId', @value = NULL;
GO
