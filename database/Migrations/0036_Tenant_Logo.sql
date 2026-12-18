/*
  The organisation's company logo, one per tenant. It is shown in the web app's top bar next to the company name,
  in the header of PDF and Excel report exports, and on labels whose image element is set to "Company logo".
  - ContentType: image/png, image/jpeg or image/svg+xml only.
  - Content:     the file itself, at most 512 KB (checked here and in the API).
  No row means no logo. Kept apart from Core.TenantSetting so reading the settings never drags the image along.
*/
CREATE TABLE Core.TenantLogo
(
    TenantId     INT             NOT NULL,
    FileName     NVARCHAR(200)   NOT NULL,
    ContentType  VARCHAR(50)     NOT NULL,
    Content      VARBINARY(MAX)  NOT NULL,
    SizeBytes    AS CAST(DATALENGTH(Content) AS INT) PERSISTED,
    ModifiedBy   BIGINT          NULL,
    ModifiedAt   DATETIME2(3)    NOT NULL CONSTRAINT DF_TenantLogo_ModifiedAt DEFAULT SYSUTCDATETIME(),
    RowVer       ROWVERSION      NOT NULL,
    CONSTRAINT PK_TenantLogo PRIMARY KEY CLUSTERED (TenantId),
    CONSTRAINT FK_TenantLogo_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT CK_TenantLogo_ContentType CHECK (ContentType IN ('image/png', 'image/jpeg', 'image/svg+xml')),
    CONSTRAINT CK_TenantLogo_Size CHECK (DATALENGTH(Content) BETWEEN 1 AND 524288)
);
GO

ALTER SECURITY POLICY Security.TenantIsolationPolicy
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.TenantLogo,
    ADD BLOCK  PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.TenantLogo;
GO

UPDATE Security.Permission SET Description = N'Edit organisation settings: company logo, security rules, language, time zone, currency and log retention'
WHERE Code = N'Platform.Tenant.Manage';
GO
