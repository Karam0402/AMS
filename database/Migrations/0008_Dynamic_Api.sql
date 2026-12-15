/*
  Phase 2: dynamic API engine.
  Configuration.ApprovedProcedure is the registry of stored procedures that tenant-designed endpoints may call.
  It is global and changed only by migration scripts reviewed by a DBA, never through the API.
  Configuration.ApiEndpoint / ApiEndpointVersion hold each tenant's endpoints, versioned and published like forms.
*/
CREATE TABLE Configuration.ApprovedProcedure
(
    ApprovedProcedureId  INT IDENTITY(1,1) NOT NULL,
    SchemaName           NVARCHAR(128)  NOT NULL,
    ProcedureName        NVARCHAR(128)  NOT NULL,
    Description          NVARCHAR(500)  NOT NULL,
    Kind                 VARCHAR(10)    NOT NULL,  -- Read, Write
    ResultShape          VARCHAR(10)    NOT NULL,  -- None, Single, List, Paged
    IsActive             BIT            NOT NULL CONSTRAINT DF_ApprovedProcedure_IsActive DEFAULT 1,
    ApprovedBy           NVARCHAR(100)  NOT NULL,
    ApprovedAt           DATETIME2(3)   NOT NULL CONSTRAINT DF_ApprovedProcedure_ApprovedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_ApprovedProcedure PRIMARY KEY CLUSTERED (ApprovedProcedureId),
    CONSTRAINT UQ_ApprovedProcedure_Name UNIQUE (SchemaName, ProcedureName),
    CONSTRAINT CK_ApprovedProcedure_Kind CHECK (Kind IN ('Read', 'Write')),
    CONSTRAINT CK_ApprovedProcedure_Shape CHECK (ResultShape IN ('None', 'Single', 'List', 'Paged')),
    -- Provisioning, security and logging procedures can never be exposed.
    CONSTRAINT CK_ApprovedProcedure_Schema CHECK (SchemaName NOT IN (N'Admin', N'Security', N'Logging', N'dbo', N'sys'))
);
GO

/* Parameters the endpoint may bind. @TenantId, @UserId and @CorrelationId are always injected by the engine and are not listed. */
CREATE TABLE Configuration.ApprovedProcedureParam
(
    ApprovedProcedureId  INT            NOT NULL,
    ParamName            NVARCHAR(128)  NOT NULL,  -- without the @
    SqlType              VARCHAR(20)    NOT NULL,
    MaxLength            INT            NULL,      -- characters for nvarchar; NULL means MAX
    NumericPrecision     TINYINT        NULL,
    NumericScale         TINYINT        NULL,
    IsRequired           BIT            NOT NULL,
    SortOrder            INT            NOT NULL,
    CONSTRAINT PK_ApprovedProcedureParam PRIMARY KEY CLUSTERED (ApprovedProcedureId, ParamName),
    CONSTRAINT FK_ApprovedProcedureParam_Procedure FOREIGN KEY (ApprovedProcedureId) REFERENCES Configuration.ApprovedProcedure (ApprovedProcedureId),
    CONSTRAINT CK_ApprovedProcedureParam_Type CHECK (SqlType IN ('int', 'bigint', 'decimal', 'nvarchar', 'bit', 'date', 'datetime2', 'uniqueidentifier')),
    CONSTRAINT CK_ApprovedProcedureParam_Injected CHECK (ParamName NOT IN (N'TenantId', N'UserId', N'CorrelationId'))
);
GO

CREATE TABLE Configuration.ApiEndpoint
(
    ApiEndpointId       INT IDENTITY(1,1) NOT NULL,
    TenantId            INT               NOT NULL,
    Code                NVARCHAR(50)      NOT NULL,
    Name                NVARCHAR(200)     NOT NULL,
    Description         NVARCHAR(1000)    NULL,
    PublishedVersionNo  INT               NULL,
    IsActive            BIT               NOT NULL CONSTRAINT DF_ApiEndpoint_IsActive DEFAULT 1,
    CreatedBy           BIGINT            NULL,
    CreatedAt           DATETIME2(3)      NOT NULL CONSTRAINT DF_ApiEndpoint_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy          BIGINT            NULL,
    ModifiedAt          DATETIME2(3)      NULL,
    RowVer              ROWVERSION        NOT NULL,
    CONSTRAINT PK_ApiEndpoint PRIMARY KEY CLUSTERED (ApiEndpointId),
    CONSTRAINT FK_ApiEndpoint_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT UQ_ApiEndpoint_Tenant_Code UNIQUE (TenantId, Code),
    -- Lower-case letters, digits and hyphens: the code is the URL segment /api/v1/dyn/{code}.
    CONSTRAINT CK_ApiEndpoint_Code CHECK (LEN(Code) >= 2 AND Code NOT LIKE N'%[^a-z0-9-]%' COLLATE Latin1_General_BIN2 AND LEFT(Code, 1) LIKE N'[a-z]' COLLATE Latin1_General_BIN2)
);
GO

CREATE TABLE Configuration.ApiEndpointVersion
(
    ApiEndpointVersionId  INT IDENTITY(1,1) NOT NULL,
    TenantId              INT               NOT NULL,
    ApiEndpointId         INT               NOT NULL,
    VersionNo             INT               NOT NULL,
    Status                TINYINT           NOT NULL,  -- 1 Draft, 2 Published, 3 Retired
    DefinitionJson        NVARCHAR(MAX)     NOT NULL,
    CreatedBy             BIGINT            NULL,
    CreatedAt             DATETIME2(3)      NOT NULL CONSTRAINT DF_ApiEndpointVersion_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy            BIGINT            NULL,
    ModifiedAt            DATETIME2(3)      NULL,
    PublishedBy           BIGINT            NULL,
    PublishedAt           DATETIME2(3)      NULL,
    RowVer                ROWVERSION        NOT NULL,
    CONSTRAINT PK_ApiEndpointVersion PRIMARY KEY CLUSTERED (ApiEndpointVersionId),
    CONSTRAINT FK_ApiEndpointVersion_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_ApiEndpointVersion_Endpoint FOREIGN KEY (ApiEndpointId) REFERENCES Configuration.ApiEndpoint (ApiEndpointId),
    CONSTRAINT UQ_ApiEndpointVersion_Version UNIQUE (ApiEndpointId, VersionNo),
    CONSTRAINT CK_ApiEndpointVersion_Status CHECK (Status IN (1, 2, 3)),
    CONSTRAINT CK_ApiEndpointVersion_Json CHECK (ISJSON(DefinitionJson) = 1)
);
GO
CREATE UNIQUE INDEX UX_ApiEndpointVersion_OneDraft ON Configuration.ApiEndpointVersion (ApiEndpointId) WHERE Status = 1;
CREATE UNIQUE INDEX UX_ApiEndpointVersion_OnePublished ON Configuration.ApiEndpointVersion (ApiEndpointId) WHERE Status = 2;
GO

ALTER SECURITY POLICY Security.TenantIsolationPolicy
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Configuration.ApiEndpoint,
    ADD BLOCK  PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Configuration.ApiEndpoint,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Configuration.ApiEndpointVersion,
    ADD BLOCK  PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Configuration.ApiEndpointVersion;
GO

MERGE Security.Permission AS target
USING (VALUES
    (N'Configuration.Api.Manage', N'Configuration', N'Design and publish dynamic API endpoints')
) AS source (Code, Module, Description)
ON target.Code = source.Code
WHEN MATCHED THEN UPDATE SET Module = source.Module, Description = source.Description, IsActive = 1
WHEN NOT MATCHED THEN INSERT (Code, Module, Description) VALUES (source.Code, source.Module, source.Description);
GO

/*
  Approved for dynamic endpoints: reading form records. Map @FormCode to a constant so each endpoint serves one form.
  To approve another procedure, add a migration that inserts it here with its parameters, after a DBA review.
*/
INSERT INTO Configuration.ApprovedProcedure (SchemaName, ProcedureName, Description, Kind, ResultShape, ApprovedBy)
VALUES (N'Data', N'usp_FormRecord_List', N'Records of one form, newest first, with optional search. Paged.', 'Read', 'Paged', N'AMS product'),
       (N'Data', N'usp_FormRecord_Get', N'One record of a form by its id.', 'Read', 'Single', N'AMS product');

INSERT INTO Configuration.ApprovedProcedureParam (ApprovedProcedureId, ParamName, SqlType, MaxLength, IsRequired, SortOrder)
SELECT p.ApprovedProcedureId, v.ParamName, v.SqlType, v.MaxLength, v.IsRequired, v.SortOrder
FROM Configuration.ApprovedProcedure AS p
JOIN (VALUES
    (N'usp_FormRecord_List', N'FormCode',   'nvarchar', 30,   1, 1),
    (N'usp_FormRecord_List', N'Search',     'nvarchar', 100,  0, 2),
    (N'usp_FormRecord_List', N'PageNumber', 'int',      NULL, 0, 3),
    (N'usp_FormRecord_List', N'PageSize',   'int',      NULL, 0, 4),
    (N'usp_FormRecord_Get',  N'FormCode',   'nvarchar', 30,   1, 1),
    (N'usp_FormRecord_Get',  N'RecordId',   'uniqueidentifier', NULL, 1, 2)
) AS v (ProcedureName, ParamName, SqlType, MaxLength, IsRequired, SortOrder)
  ON v.ProcedureName = p.ProcedureName AND p.SchemaName = N'Data';
GO
