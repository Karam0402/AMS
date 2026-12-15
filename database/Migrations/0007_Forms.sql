/*
  Phase 2: metadata-driven forms.
  Configuration schema: form definitions (versioned), field types and lookup lists.
  Data schema: records captured through published forms, their search index and change history.
  A form is edited as a JSON draft; publishing freezes the draft and copies its sections and fields into
  Configuration.FormSection / Configuration.FormField so the database can index and enforce them.
*/
IF SCHEMA_ID(N'Data') IS NULL EXEC (N'CREATE SCHEMA Data AUTHORIZATION dbo;');
GO
GRANT EXECUTE ON SCHEMA::Data TO AmsAppRole;
GO

/* Built-in field types, shipped with the product (global, not per tenant). */
CREATE TABLE Configuration.FieldType
(
    Code         VARCHAR(20)    NOT NULL,
    Name         NVARCHAR(100)  NOT NULL,
    DataType     VARCHAR(20)    NOT NULL,  -- string, integer, decimal, date, datetime, boolean, list
    SortOrder    INT            NOT NULL,
    IsActive     BIT            NOT NULL CONSTRAINT DF_FieldType_IsActive DEFAULT 1,
    CONSTRAINT PK_FieldType PRIMARY KEY CLUSTERED (Code)
);
GO

MERGE Configuration.FieldType AS target
USING (VALUES
    ('text',        N'Text',              'string',   10),
    ('textarea',    N'Long text',         'string',   20),
    ('number',      N'Whole number',      'integer',  30),
    ('decimal',     N'Decimal number',    'decimal',  40),
    ('date',        N'Date',              'date',     50),
    ('datetime',    N'Date and time',     'datetime', 60),
    ('boolean',     N'Yes / No',          'boolean',  70),
    ('dropdown',    N'Dropdown',          'string',   80),
    ('multiselect', N'Multi-select',      'list',     90),
    ('email',       N'Email',             'string',  100),
    ('phone',       N'Phone',             'string',  110)
) AS source (Code, Name, DataType, SortOrder)
ON target.Code = source.Code
WHEN MATCHED THEN UPDATE SET Name = source.Name, DataType = source.DataType, SortOrder = source.SortOrder, IsActive = 1
WHEN NOT MATCHED THEN INSERT (Code, Name, DataType, SortOrder) VALUES (source.Code, source.Name, source.DataType, source.SortOrder);
GO

CREATE TABLE Configuration.Form
(
    FormId              INT IDENTITY(1,1) NOT NULL,
    TenantId            INT               NOT NULL,
    Code                NVARCHAR(30)      NOT NULL,
    Name                NVARCHAR(200)     NOT NULL,
    Description         NVARCHAR(1000)    NULL,
    Module              NVARCHAR(50)      NOT NULL CONSTRAINT DF_Form_Module DEFAULT N'General',
    PublishedVersionNo  INT               NULL,
    IsActive            BIT               NOT NULL CONSTRAINT DF_Form_IsActive DEFAULT 1,
    CreatedBy           BIGINT            NULL,
    CreatedAt           DATETIME2(3)      NOT NULL CONSTRAINT DF_Form_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy          BIGINT            NULL,
    ModifiedAt          DATETIME2(3)      NULL,
    RowVer              ROWVERSION        NOT NULL,
    CONSTRAINT PK_Form PRIMARY KEY CLUSTERED (FormId),
    CONSTRAINT FK_Form_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT UQ_Form_Tenant_Code UNIQUE (TenantId, Code),
    -- Upper-case letters, digits and underscore, starting with a letter. Used in permission codes and record numbers.
    CONSTRAINT CK_Form_Code CHECK (LEN(Code) >= 2 AND Code NOT LIKE N'%[^A-Z0-9_]%' COLLATE Latin1_General_BIN2 AND LEFT(Code, 1) LIKE N'[A-Z]' COLLATE Latin1_General_BIN2)
);
GO

CREATE TABLE Configuration.FormVersion
(
    FormVersionId   INT IDENTITY(1,1) NOT NULL,
    TenantId        INT               NOT NULL,
    FormId          INT               NOT NULL,
    VersionNo       INT               NOT NULL,
    Status          TINYINT           NOT NULL,  -- 1 Draft, 2 Published, 3 Retired
    DefinitionJson  NVARCHAR(MAX)     NOT NULL,
    Checksum        VARBINARY(32)     NULL,      -- SHA-256 of DefinitionJson, set when published
    CreatedBy       BIGINT            NULL,
    CreatedAt       DATETIME2(3)      NOT NULL CONSTRAINT DF_FormVersion_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy      BIGINT            NULL,
    ModifiedAt      DATETIME2(3)      NULL,
    PublishedBy     BIGINT            NULL,
    PublishedAt     DATETIME2(3)      NULL,
    RowVer          ROWVERSION        NOT NULL,
    CONSTRAINT PK_FormVersion PRIMARY KEY CLUSTERED (FormVersionId),
    CONSTRAINT FK_FormVersion_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_FormVersion_Form FOREIGN KEY (FormId) REFERENCES Configuration.Form (FormId),
    CONSTRAINT UQ_FormVersion_Form_Version UNIQUE (FormId, VersionNo),
    CONSTRAINT CK_FormVersion_Status CHECK (Status IN (1, 2, 3)),
    CONSTRAINT CK_FormVersion_Json CHECK (ISJSON(DefinitionJson) = 1)
);
GO
-- At most one draft and one published version per form.
CREATE UNIQUE INDEX UX_FormVersion_OneDraft ON Configuration.FormVersion (FormId) WHERE Status = 1;
CREATE UNIQUE INDEX UX_FormVersion_OnePublished ON Configuration.FormVersion (FormId) WHERE Status = 2;
GO

CREATE TABLE Configuration.FormSection
(
    FormSectionId   INT IDENTITY(1,1) NOT NULL,
    TenantId        INT               NOT NULL,
    FormVersionId   INT               NOT NULL,
    Code            NVARCHAR(50)      NOT NULL,
    Title           NVARCHAR(200)     NOT NULL,
    Columns         TINYINT           NOT NULL CONSTRAINT DF_FormSection_Columns DEFAULT 1,
    SortOrder       INT               NOT NULL,
    CONSTRAINT PK_FormSection PRIMARY KEY CLUSTERED (FormSectionId),
    CONSTRAINT FK_FormSection_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_FormSection_Version FOREIGN KEY (FormVersionId) REFERENCES Configuration.FormVersion (FormVersionId),
    CONSTRAINT UQ_FormSection_Version_Code UNIQUE (FormVersionId, Code),
    CONSTRAINT CK_FormSection_Columns CHECK (Columns BETWEEN 1 AND 4)
);
GO

CREATE TABLE Configuration.FormField
(
    FormFieldId     INT IDENTITY(1,1) NOT NULL,
    TenantId        INT               NOT NULL,
    FormVersionId   INT               NOT NULL,
    Code            NVARCHAR(50)      NOT NULL,
    Label           NVARCHAR(200)     NOT NULL,
    FieldTypeCode   VARCHAR(20)       NOT NULL,
    SectionCode     NVARCHAR(50)      NULL,
    SortOrder       INT               NOT NULL,
    IsRequired      BIT               NOT NULL,
    IsUnique        BIT               NOT NULL,
    IsSearchable    BIT               NOT NULL,
    IsHidden        BIT               NOT NULL,
    LookupListCode  NVARCHAR(50)      NULL,
    CONSTRAINT PK_FormField PRIMARY KEY CLUSTERED (FormFieldId),
    CONSTRAINT FK_FormField_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_FormField_Version FOREIGN KEY (FormVersionId) REFERENCES Configuration.FormVersion (FormVersionId),
    CONSTRAINT FK_FormField_Type FOREIGN KEY (FieldTypeCode) REFERENCES Configuration.FieldType (Code),
    CONSTRAINT UQ_FormField_Version_Code UNIQUE (FormVersionId, Code)
);
GO

CREATE TABLE Configuration.LookupList
(
    LookupListId    INT IDENTITY(1,1) NOT NULL,
    TenantId        INT               NOT NULL,
    Code            NVARCHAR(50)      NOT NULL,
    Name            NVARCHAR(200)     NOT NULL,
    IsActive        BIT               NOT NULL CONSTRAINT DF_LookupList_IsActive DEFAULT 1,
    CreatedBy       BIGINT            NULL,
    CreatedAt       DATETIME2(3)      NOT NULL CONSTRAINT DF_LookupList_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy      BIGINT            NULL,
    ModifiedAt      DATETIME2(3)      NULL,
    RowVer          ROWVERSION        NOT NULL,
    CONSTRAINT PK_LookupList PRIMARY KEY CLUSTERED (LookupListId),
    CONSTRAINT FK_LookupList_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT UQ_LookupList_Tenant_Code UNIQUE (TenantId, Code)
);
GO

CREATE TABLE Configuration.LookupItem
(
    LookupItemId    INT IDENTITY(1,1) NOT NULL,
    TenantId        INT               NOT NULL,
    LookupListId    INT               NOT NULL,
    Code            NVARCHAR(50)      NOT NULL,
    Label           NVARCHAR(200)     NOT NULL,
    SortOrder       INT               NOT NULL CONSTRAINT DF_LookupItem_SortOrder DEFAULT 0,
    IsActive        BIT               NOT NULL CONSTRAINT DF_LookupItem_IsActive DEFAULT 1,
    CONSTRAINT PK_LookupItem PRIMARY KEY CLUSTERED (LookupItemId),
    CONSTRAINT FK_LookupItem_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_LookupItem_List FOREIGN KEY (LookupListId) REFERENCES Configuration.LookupList (LookupListId),
    CONSTRAINT UQ_LookupItem_List_Code UNIQUE (LookupListId, Code)
);
GO

/* Records: the values are a JSON object keyed by field code, validated by the API against the published form. */
CREATE TABLE Data.FormRecord
(
    RecordId        BIGINT IDENTITY(1,1) NOT NULL,
    PublicId        UNIQUEIDENTIFIER  NOT NULL CONSTRAINT DF_FormRecord_PublicId DEFAULT NEWSEQUENTIALID(),
    TenantId        INT               NOT NULL,
    FormId          INT               NOT NULL,
    FormVersionNo   INT               NOT NULL,
    RecordNo        NVARCHAR(60)      NOT NULL,
    DataJson        NVARCHAR(MAX)     NOT NULL,
    IsDeleted       BIT               NOT NULL CONSTRAINT DF_FormRecord_IsDeleted DEFAULT 0,
    CreatedBy       BIGINT            NULL,
    CreatedAt       DATETIME2(3)      NOT NULL CONSTRAINT DF_FormRecord_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy      BIGINT            NULL,
    ModifiedAt      DATETIME2(3)      NULL,
    RowVer          ROWVERSION        NOT NULL,
    CONSTRAINT PK_FormRecord PRIMARY KEY CLUSTERED (RecordId),
    CONSTRAINT FK_FormRecord_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_FormRecord_Form FOREIGN KEY (FormId) REFERENCES Configuration.Form (FormId),
    CONSTRAINT UQ_FormRecord_PublicId UNIQUE (PublicId),
    CONSTRAINT CK_FormRecord_Json CHECK (ISJSON(DataJson) = 1)
);
GO
CREATE INDEX IX_FormRecord_Tenant_Form ON Data.FormRecord (TenantId, FormId, IsDeleted, RecordId DESC);
CREATE UNIQUE INDEX UX_FormRecord_Tenant_RecordNo ON Data.FormRecord (TenantId, RecordNo);
GO

/*
  Search and uniqueness index: one row per record per searchable or unique field, maintained by the record procedures.
  This lets every tenant search and enforce uniqueness on its own fields without schema changes.
*/
CREATE TABLE Data.FormRecordIndex
(
    TenantId    INT            NOT NULL,
    RecordId    BIGINT         NOT NULL,
    FormId      INT            NOT NULL,
    FieldCode   NVARCHAR(50)   NOT NULL,
    ValueText   NVARCHAR(400)  NOT NULL,
    IsUnique    BIT            NOT NULL,
    CONSTRAINT PK_FormRecordIndex PRIMARY KEY CLUSTERED (RecordId, FieldCode),
    CONSTRAINT FK_FormRecordIndex_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_FormRecordIndex_Record FOREIGN KEY (RecordId) REFERENCES Data.FormRecord (RecordId)
);
GO
CREATE UNIQUE INDEX UX_FormRecordIndex_Unique ON Data.FormRecordIndex (TenantId, FormId, FieldCode, ValueText) WHERE IsUnique = 1;
CREATE INDEX IX_FormRecordIndex_Search ON Data.FormRecordIndex (TenantId, FormId, ValueText) INCLUDE (RecordId);
GO

CREATE TABLE Data.FormRecordHistory
(
    FormRecordHistoryId  BIGINT IDENTITY(1,1) NOT NULL,
    TenantId             INT            NOT NULL,
    RecordId             BIGINT         NOT NULL,
    ChangeType           VARCHAR(20)    NOT NULL,
    FormVersionNo        INT            NOT NULL,
    OldDataJson          NVARCHAR(MAX)  NULL,
    NewDataJson          NVARCHAR(MAX)  NULL,
    ChangedBy            BIGINT         NULL,
    ChangedAt            DATETIME2(3)   NOT NULL CONSTRAINT DF_FormRecordHistory_ChangedAt DEFAULT SYSUTCDATETIME(),
    CorrelationId        VARCHAR(64)    NULL,
    CONSTRAINT PK_FormRecordHistory PRIMARY KEY CLUSTERED (FormRecordHistoryId),
    CONSTRAINT FK_FormRecordHistory_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_FormRecordHistory_Record FOREIGN KEY (RecordId) REFERENCES Data.FormRecord (RecordId),
    CONSTRAINT CK_FormRecordHistory_Type CHECK (ChangeType IN ('Create', 'Update', 'Delete'))
);
GO
CREATE INDEX IX_FormRecordHistory_Record ON Data.FormRecordHistory (RecordId, ChangedAt);
GO

CREATE TRIGGER Data.TR_FormRecordHistory_Immutable ON Data.FormRecordHistory
AFTER UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;
    THROW 52999, 'HISTORY_IMMUTABLE|Record history cannot be changed.', 1;
END;
GO

ALTER SECURITY POLICY Security.TenantIsolationPolicy
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Configuration.Form,
    ADD BLOCK  PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Configuration.Form,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Configuration.FormVersion,
    ADD BLOCK  PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Configuration.FormVersion,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Configuration.FormSection,
    ADD BLOCK  PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Configuration.FormSection,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Configuration.FormField,
    ADD BLOCK  PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Configuration.FormField,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Configuration.LookupList,
    ADD BLOCK  PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Configuration.LookupList,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Configuration.LookupItem,
    ADD BLOCK  PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Configuration.LookupItem,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Data.FormRecord,
    ADD BLOCK  PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Data.FormRecord,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Data.FormRecordIndex,
    ADD BLOCK  PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Data.FormRecordIndex,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Data.FormRecordHistory,
    ADD BLOCK  PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Data.FormRecordHistory;
GO

/* Form Builder permissions. Per-form record permissions (Form.{CODE}.View/Create/Edit/Delete) are added when a form is first published. */
MERGE Security.Permission AS target
USING (VALUES
    (N'Configuration.Forms.View',     N'Configuration', N'View form definitions'),
    (N'Configuration.Forms.Design',   N'Configuration', N'Create forms and edit drafts in the Form Builder'),
    (N'Configuration.Forms.Publish',  N'Configuration', N'Publish form versions'),
    (N'Configuration.Lookups.Manage', N'Configuration', N'Create and edit dropdown lists')
) AS source (Code, Module, Description)
ON target.Code = source.Code
WHEN MATCHED THEN UPDATE SET Module = source.Module, Description = source.Description, IsActive = 1
WHEN NOT MATCHED THEN INSERT (Code, Module, Description) VALUES (source.Code, source.Module, source.Description);
GO
