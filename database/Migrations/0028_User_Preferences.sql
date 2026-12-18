/*
  Language, currency and time zone at two levels, plus the other user master fields.
  - Core.TenantSetting.LanguageCode: the organisation's language (time zone and currency are already there).
  - Security.UserAccount: the user's own language, currency and time zone. NULL means "use the organisation's".
    The effective value is the user's when set, otherwise the organisation's (Security.usp_User_GetProfile returns it).
  - Security.UserAccount.ReportingManagerId: who the user reports to (another user of the same tenant).
  - Security.UserAccount.DefaultScreen: the screen the web app opens after sign-in, such as /assets. NULL = the usual home.
  The existing LocationId is shown as the user's primary location.
*/
ALTER TABLE Core.TenantSetting ADD
    LanguageCode  VARCHAR(10)  NOT NULL CONSTRAINT DF_TenantSetting_Language DEFAULT 'en',
    CONSTRAINT CK_TenantSetting_Language CHECK (LanguageCode LIKE '[a-z][a-z]' OR LanguageCode LIKE '[a-z][a-z]-[A-Z][A-Z]');
GO

ALTER TABLE Security.UserAccount ADD
    ReportingManagerId  BIGINT         NULL,
    LanguageCode        VARCHAR(10)    NULL,
    CurrencyCode        CHAR(3)        NULL,
    TimeZone            NVARCHAR(64)   NULL,
    DefaultScreen       NVARCHAR(100)  NULL;
GO

ALTER TABLE Security.UserAccount ADD
    CONSTRAINT FK_UserAccount_ReportingManager FOREIGN KEY (ReportingManagerId) REFERENCES Security.UserAccount (UserId),
    CONSTRAINT CK_UserAccount_ReportingManager CHECK (ReportingManagerId IS NULL OR ReportingManagerId <> UserId),
    CONSTRAINT CK_UserAccount_Language CHECK (LanguageCode IS NULL OR LanguageCode LIKE '[a-z][a-z]' OR LanguageCode LIKE '[a-z][a-z]-[A-Z][A-Z]'),
    CONSTRAINT CK_UserAccount_Currency CHECK (CurrencyCode IS NULL OR CurrencyCode LIKE '[A-Z][A-Z][A-Z]'),
    CONSTRAINT CK_UserAccount_DefaultScreen CHECK (DefaultScreen IS NULL OR DefaultScreen LIKE '/%');
GO

CREATE INDEX IX_UserAccount_ReportingManager ON Security.UserAccount (ReportingManagerId) WHERE ReportingManagerId IS NOT NULL;
GO

UPDATE Security.Permission SET Description = N'Edit organisation settings: security rules, language, time zone, currency and log retention'
WHERE Code = N'Platform.Tenant.Manage';
GO
