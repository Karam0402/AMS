/*
  Multi-language screens, maintained from the application.
  - Core.Language: the languages on offer (code such as hi or pt-BR, English and native name, right-to-left).
  - Core.Translation: the global text of every screen label, by key and language (for example asset.form.department, hi).
    Maintained by the SYSTEM organisation (permission System.Translations.Manage). No row-level security: it is a
    platform catalogue like Core.Menu.
  - Core.TenantTranslation: an organisation's own wording for a key, which wins over the global text for that
    organisation only (permission Platform.Translations.Manage). Row-level security like every tenant table.
  The web app loads one bundle per language: English, then the organisation's English, then the language, then the
  organisation's text for the language, each overriding the one before. A missing key falls back to English.
  Master data (category names and so on) can later use the same tables with keys such as master.category.<code>.
*/
CREATE TABLE Core.Language
(
    LanguageCode  VARCHAR(10)    NOT NULL,
    Name          NVARCHAR(100)  NOT NULL,
    NativeName    NVARCHAR(100)  NOT NULL,
    IsRtl         BIT            NOT NULL CONSTRAINT DF_Language_IsRtl DEFAULT 0,
    SortOrder     INT            NOT NULL CONSTRAINT DF_Language_SortOrder DEFAULT 0,
    IsActive      BIT            NOT NULL CONSTRAINT DF_Language_IsActive DEFAULT 1,
    CreatedBy     BIGINT         NULL,
    CreatedAt     DATETIME2(3)   NOT NULL CONSTRAINT DF_Language_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy    BIGINT         NULL,
    ModifiedAt    DATETIME2(3)   NULL,
    RowVer        ROWVERSION     NOT NULL,
    CONSTRAINT PK_Language PRIMARY KEY CLUSTERED (LanguageCode),
    CONSTRAINT CK_Language_Code CHECK (LanguageCode LIKE '[a-z][a-z]' OR LanguageCode LIKE '[a-z][a-z]-[A-Z][A-Z]')
);
GO

CREATE TABLE Core.Translation
(
    LanguageCode  VARCHAR(10)     NOT NULL,
    TextKey       VARCHAR(200)    NOT NULL,
    Text          NVARCHAR(2000)  NOT NULL,
    -- NULL until someone edits the row: the deployment seed keeps unedited rows in step with the code.
    ModifiedBy    BIGINT          NULL,
    ModifiedAt    DATETIME2(7)    NOT NULL CONSTRAINT DF_Translation_ModifiedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_Translation PRIMARY KEY CLUSTERED (LanguageCode, TextKey),
    CONSTRAINT FK_Translation_Language FOREIGN KEY (LanguageCode) REFERENCES Core.Language (LanguageCode),
    CONSTRAINT CK_Translation_Key CHECK (TextKey NOT LIKE '%[^A-Za-z0-9_.-]%' AND LEN(TextKey) > 0)
);
GO

CREATE TABLE Core.TenantTranslation
(
    TenantId      INT             NOT NULL,
    LanguageCode  VARCHAR(10)     NOT NULL,
    TextKey       VARCHAR(200)    NOT NULL,
    Text          NVARCHAR(2000)  NOT NULL,
    ModifiedBy    BIGINT          NULL,
    ModifiedAt    DATETIME2(7)    NOT NULL CONSTRAINT DF_TenantTranslation_ModifiedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_TenantTranslation PRIMARY KEY CLUSTERED (TenantId, LanguageCode, TextKey),
    CONSTRAINT FK_TenantTranslation_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_TenantTranslation_Language FOREIGN KEY (LanguageCode) REFERENCES Core.Language (LanguageCode),
    CONSTRAINT CK_TenantTranslation_Key CHECK (TextKey NOT LIKE '%[^A-Za-z0-9_.-]%' AND LEN(TextKey) > 0)
);
GO

/* Tracks deletions too, so a bundle's version changes whenever any of its text does (see Core.usp_Translation_Bundle). */
CREATE TABLE Core.TranslationVersion
(
    TenantId      INT          NOT NULL,   -- 0 = the global text
    LanguageCode  VARCHAR(10)  NOT NULL,
    Version       INT          NOT NULL CONSTRAINT DF_TranslationVersion_Version DEFAULT 1,
    CONSTRAINT PK_TranslationVersion PRIMARY KEY CLUSTERED (TenantId, LanguageCode)
);
GO

ALTER SECURITY POLICY Security.TenantIsolationPolicy
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.TenantTranslation,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.TenantTranslation;
GO

INSERT INTO Core.Language (LanguageCode, Name, NativeName, IsRtl, SortOrder)
VALUES ('en', N'English', N'English', 0, 10),
       ('hi', N'Hindi',   N'हिन्दी',  0, 20);
GO

/* Who maintains the text. */
IF NOT EXISTS (SELECT 1 FROM Security.Permission WHERE Code = N'System.Translations.Manage')
    INSERT INTO Security.Permission (Code, Module, Description)
    VALUES (N'System.Translations.Manage', N'System', N'Maintain languages and the global screen text in every language (SYSTEM tenant only)');
IF NOT EXISTS (SELECT 1 FROM Security.Permission WHERE Code = N'Platform.Translations.Manage')
    INSERT INTO Security.Permission (Code, Module, Description)
    VALUES (N'Platform.Translations.Manage', N'Platform', N'Change the organisation''s own wording of screen text in any language');
GO

/* The Translation Manager in the menu: Platform (global text) and Administration (the organisation's wording). */
DECLARE @Platform INT = (SELECT MenuId FROM Core.Menu WHERE Code = 'PLATFORM');
DECLARE @Admin INT = (SELECT MenuId FROM Core.Menu WHERE Code = 'ADMIN');
IF @Platform IS NOT NULL AND NOT EXISTS (SELECT 1 FROM Core.Menu WHERE Code = 'PLT_TRANSLATIONS')
BEGIN
    INSERT INTO Core.Menu (Code, Label, ParentMenuId, Route, Icon, SortOrder)
    VALUES ('PLT_TRANSLATIONS', N'Translations', @Platform, N'/system/translations', 'language', 40);
    INSERT INTO Core.MenuPermission (MenuId, PermissionCode) VALUES (SCOPE_IDENTITY(), N'System.Translations.Manage');
END;
IF @Admin IS NOT NULL AND NOT EXISTS (SELECT 1 FROM Core.Menu WHERE Code = 'ADM_TRANSLATIONS')
BEGIN
    INSERT INTO Core.Menu (Code, Label, ParentMenuId, Route, Icon, SortOrder)
    VALUES ('ADM_TRANSLATIONS', N'Translations', @Admin, N'/admin/translations', 'language', 60);
    INSERT INTO Core.MenuPermission (MenuId, PermissionCode) VALUES (SCOPE_IDENTITY(), N'Platform.Translations.Manage');
END;
GO
