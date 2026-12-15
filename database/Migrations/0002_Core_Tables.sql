/* Core schema: tenants and shared organisation data. Every tenant-owned table carries TenantId. */

CREATE TABLE Core.Tenant
(
    TenantId          INT IDENTITY(1,1) NOT NULL,
    PublicId          UNIQUEIDENTIFIER  NOT NULL CONSTRAINT DF_Tenant_PublicId DEFAULT NEWSEQUENTIALID(),
    Code              NVARCHAR(50)      NOT NULL,
    Name              NVARCHAR(200)     NOT NULL,
    Status            TINYINT           NOT NULL CONSTRAINT DF_Tenant_Status DEFAULT 1,  -- 1 Active, 2 Suspended, 3 Closed
    TimeZoneId        NVARCHAR(64)      NOT NULL CONSTRAINT DF_Tenant_TimeZone DEFAULT N'UTC',
    DefaultCurrency   CHAR(3)           NOT NULL CONSTRAINT DF_Tenant_Currency DEFAULT 'USD',
    CreatedBy         BIGINT            NULL,
    CreatedAt         DATETIME2(3)      NOT NULL CONSTRAINT DF_Tenant_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy        BIGINT            NULL,
    ModifiedAt        DATETIME2(3)      NULL,
    RowVer            ROWVERSION        NOT NULL,
    CONSTRAINT PK_Tenant PRIMARY KEY CLUSTERED (TenantId),
    CONSTRAINT UQ_Tenant_Code UNIQUE (Code),
    CONSTRAINT UQ_Tenant_PublicId UNIQUE (PublicId),
    CONSTRAINT CK_Tenant_Status CHECK (Status IN (1, 2, 3)),
    CONSTRAINT CK_Tenant_Code CHECK (LEN(Code) >= 2)
);
GO

CREATE TABLE Core.Organization
(
    OrganizationId    INT IDENTITY(1,1) NOT NULL,
    TenantId          INT               NOT NULL,
    Code              NVARCHAR(50)      NOT NULL,
    Name              NVARCHAR(200)     NOT NULL,
    IsActive          BIT               NOT NULL CONSTRAINT DF_Organization_IsActive DEFAULT 1,
    IsDeleted         BIT               NOT NULL CONSTRAINT DF_Organization_IsDeleted DEFAULT 0,
    CreatedBy         BIGINT            NULL,
    CreatedAt         DATETIME2(3)      NOT NULL CONSTRAINT DF_Organization_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy        BIGINT            NULL,
    ModifiedAt        DATETIME2(3)      NULL,
    RowVer            ROWVERSION        NOT NULL,
    CONSTRAINT PK_Organization PRIMARY KEY CLUSTERED (OrganizationId),
    CONSTRAINT FK_Organization_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT UQ_Organization_Tenant_Code UNIQUE (TenantId, Code)
);
GO

CREATE TABLE Core.Location
(
    LocationId        INT IDENTITY(1,1) NOT NULL,
    TenantId          INT               NOT NULL,
    OrganizationId    INT               NULL,
    ParentLocationId  INT               NULL,
    Code              NVARCHAR(50)      NOT NULL,
    Name              NVARCHAR(200)     NOT NULL,
    LocationType      NVARCHAR(30)      NOT NULL CONSTRAINT DF_Location_Type DEFAULT N'Site', -- Site, Building, Floor, Room, Area
    Address           NVARCHAR(500)     NULL,
    IsActive          BIT               NOT NULL CONSTRAINT DF_Location_IsActive DEFAULT 1,
    IsDeleted         BIT               NOT NULL CONSTRAINT DF_Location_IsDeleted DEFAULT 0,
    CreatedBy         BIGINT            NULL,
    CreatedAt         DATETIME2(3)      NOT NULL CONSTRAINT DF_Location_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy        BIGINT            NULL,
    ModifiedAt        DATETIME2(3)      NULL,
    RowVer            ROWVERSION        NOT NULL,
    CONSTRAINT PK_Location PRIMARY KEY CLUSTERED (LocationId),
    CONSTRAINT FK_Location_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_Location_Organization FOREIGN KEY (OrganizationId) REFERENCES Core.Organization (OrganizationId),
    CONSTRAINT FK_Location_Parent FOREIGN KEY (ParentLocationId) REFERENCES Core.Location (LocationId),
    CONSTRAINT UQ_Location_Tenant_Code UNIQUE (TenantId, Code),
    CONSTRAINT CK_Location_NotOwnParent CHECK (ParentLocationId IS NULL OR ParentLocationId <> LocationId)
);
GO
CREATE INDEX IX_Location_Tenant_Parent ON Core.Location (TenantId, ParentLocationId);
GO

CREATE TABLE Core.Department
(
    DepartmentId        INT IDENTITY(1,1) NOT NULL,
    TenantId            INT               NOT NULL,
    OrganizationId      INT               NULL,
    ParentDepartmentId  INT               NULL,
    Code                NVARCHAR(50)      NOT NULL,
    Name                NVARCHAR(200)     NOT NULL,
    IsActive            BIT               NOT NULL CONSTRAINT DF_Department_IsActive DEFAULT 1,
    IsDeleted           BIT               NOT NULL CONSTRAINT DF_Department_IsDeleted DEFAULT 0,
    CreatedBy           BIGINT            NULL,
    CreatedAt           DATETIME2(3)      NOT NULL CONSTRAINT DF_Department_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy          BIGINT            NULL,
    ModifiedAt          DATETIME2(3)      NULL,
    RowVer              ROWVERSION        NOT NULL,
    CONSTRAINT PK_Department PRIMARY KEY CLUSTERED (DepartmentId),
    CONSTRAINT FK_Department_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_Department_Organization FOREIGN KEY (OrganizationId) REFERENCES Core.Organization (OrganizationId),
    CONSTRAINT FK_Department_Parent FOREIGN KEY (ParentDepartmentId) REFERENCES Core.Department (DepartmentId),
    CONSTRAINT UQ_Department_Tenant_Code UNIQUE (TenantId, Code),
    CONSTRAINT CK_Department_NotOwnParent CHECK (ParentDepartmentId IS NULL OR ParentDepartmentId <> DepartmentId)
);
GO

/* Tenant number sequences for auto-generated numbers such as asset codes (AST-{YYYY}-{00000}). */
CREATE TABLE Core.NumberSequence
(
    TenantId      INT           NOT NULL,
    SequenceKey   NVARCHAR(50)  NOT NULL,
    Pattern       NVARCHAR(100) NOT NULL,  -- tokens: {YYYY} {YY} {MM} {N}
    Padding       TINYINT       NOT NULL CONSTRAINT DF_NumberSequence_Padding DEFAULT 5,
    NextValue     BIGINT        NOT NULL CONSTRAINT DF_NumberSequence_NextValue DEFAULT 1,
    ResetYearly   BIT           NOT NULL CONSTRAINT DF_NumberSequence_ResetYearly DEFAULT 0,
    CurrentYear   SMALLINT      NULL,
    ModifiedAt    DATETIME2(3)  NULL,
    CONSTRAINT PK_NumberSequence PRIMARY KEY CLUSTERED (TenantId, SequenceKey),
    CONSTRAINT FK_NumberSequence_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT CK_NumberSequence_Padding CHECK (Padding BETWEEN 1 AND 12),
    CONSTRAINT CK_NumberSequence_NextValue CHECK (NextValue >= 1)
);
GO

/* Transactional outbox: integration events written in the same transaction as the business change. */
CREATE TABLE Core.OutboxMessage
(
    OutboxMessageId  BIGINT IDENTITY(1,1) NOT NULL,
    TenantId         INT            NOT NULL,
    Module           NVARCHAR(50)   NOT NULL,
    EventType        NVARCHAR(200)  NOT NULL,
    Payload          NVARCHAR(MAX)  NOT NULL,
    CorrelationId    VARCHAR(64)    NULL,
    OccurredAt       DATETIME2(3)   NOT NULL CONSTRAINT DF_OutboxMessage_OccurredAt DEFAULT SYSUTCDATETIME(),
    ProcessedAt      DATETIME2(3)   NULL,
    Attempts         INT            NOT NULL CONSTRAINT DF_OutboxMessage_Attempts DEFAULT 0,
    LastError        NVARCHAR(2000) NULL,
    CONSTRAINT PK_OutboxMessage PRIMARY KEY CLUSTERED (OutboxMessageId),
    CONSTRAINT CK_OutboxMessage_Payload CHECK (ISJSON(Payload) = 1)
);
GO
CREATE INDEX IX_OutboxMessage_Pending ON Core.OutboxMessage (OccurredAt) WHERE ProcessedAt IS NULL;
GO
