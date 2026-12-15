/*
  Logging schema: API, database, security and client logs, plus the immutable business audit trail.
  Log tables are not under Row-Level Security because the background writer inserts entries for many tenants;
  reads go only through procedures that filter by the caller's SESSION_CONTEXT tenant.
*/

CREATE TABLE Logging.ApiExecutionLog
(
    ApiExecutionLogId  BIGINT IDENTITY(1,1) NOT NULL,
    TenantId           INT            NULL,
    UserId             BIGINT         NULL,
    CorrelationId      VARCHAR(64)    NOT NULL,
    ApiName            NVARCHAR(200)  NOT NULL,
    ApiIdentifier      NVARCHAR(200)  NULL,
    ApiConfigVersion   INT            NULL,
    Module             NVARCHAR(50)   NULL,
    HttpMethod         VARCHAR(10)    NOT NULL,
    Path               NVARCHAR(400)  NOT NULL,
    QueryString        NVARCHAR(2000) NULL,
    RequestAt          DATETIME2(3)   NOT NULL,
    ResponseAt         DATETIME2(3)   NOT NULL,
    DurationMs         INT            NOT NULL,
    StatusCode         SMALLINT       NOT NULL,
    IsSuccess          BIT            NOT NULL,
    RequestPayload     NVARCHAR(MAX)  NULL,  -- masked
    ErrorCode          NVARCHAR(100)  NULL,
    ErrorMessage       NVARCHAR(2000) NULL,
    ExceptionDetail    NVARCHAR(MAX)  NULL,
    ClientIp           VARCHAR(64)    NULL,
    UserAgent          NVARCHAR(400)  NULL,
    LoggedAt           DATETIME2(3)   NOT NULL CONSTRAINT DF_ApiExecutionLog_LoggedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_ApiExecutionLog PRIMARY KEY CLUSTERED (ApiExecutionLogId)
);
GO
CREATE INDEX IX_ApiExecutionLog_Correlation ON Logging.ApiExecutionLog (CorrelationId);
CREATE INDEX IX_ApiExecutionLog_Tenant_Time ON Logging.ApiExecutionLog (TenantId, RequestAt) INCLUDE (ApiName, StatusCode, DurationMs);
GO

CREATE TABLE Logging.DbExecutionLog
(
    DbExecutionLogId  BIGINT IDENTITY(1,1) NOT NULL,
    TenantId          INT              NULL,
    UserId            BIGINT           NULL,
    CorrelationId     VARCHAR(64)      NOT NULL,
    ProcedureName     NVARCHAR(256)    NOT NULL,
    OperationId       UNIQUEIDENTIFIER NOT NULL,
    ApiIdentifier     NVARCHAR(200)    NULL,
    Module            NVARCHAR(50)     NULL,
    StartedAt         DATETIME2(3)     NOT NULL,
    EndedAt           DATETIME2(3)     NOT NULL,
    DurationMs        INT              NOT NULL,
    RowsAffected      INT              NULL,
    IsSuccess         BIT              NOT NULL,
    SqlErrorNumber    INT              NULL,
    ErrorMessage      NVARCHAR(2000)   NULL,
    LoggedAt          DATETIME2(3)     NOT NULL CONSTRAINT DF_DbExecutionLog_LoggedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_DbExecutionLog PRIMARY KEY CLUSTERED (DbExecutionLogId)
);
GO
CREATE INDEX IX_DbExecutionLog_Correlation ON Logging.DbExecutionLog (CorrelationId);
CREATE INDEX IX_DbExecutionLog_Tenant_Time ON Logging.DbExecutionLog (TenantId, StartedAt) INCLUDE (ProcedureName, IsSuccess, DurationMs);
GO

CREATE TABLE Logging.BusinessAuditLog
(
    BusinessAuditLogId  BIGINT IDENTITY(1,1) NOT NULL,
    TenantId            INT            NOT NULL,
    Module              NVARCHAR(50)   NOT NULL,
    EntityType          NVARCHAR(100)  NOT NULL,
    EntityId            NVARCHAR(64)   NOT NULL,
    Action              VARCHAR(20)    NOT NULL,
    ChangedFields       NVARCHAR(MAX)  NULL,  -- JSON array of field names
    OldValues           NVARCHAR(MAX)  NULL,  -- JSON object
    NewValues           NVARCHAR(MAX)  NULL,  -- JSON object
    ChangedBy           BIGINT         NULL,
    ChangedAt           DATETIME2(3)   NOT NULL CONSTRAINT DF_BusinessAuditLog_ChangedAt DEFAULT SYSUTCDATETIME(),
    CorrelationId       VARCHAR(64)    NULL,
    CONSTRAINT PK_BusinessAuditLog PRIMARY KEY CLUSTERED (BusinessAuditLogId),
    CONSTRAINT CK_BusinessAuditLog_Action CHECK (Action IN ('Create', 'Update', 'Delete', 'StatusChange', 'Restore')),
    CONSTRAINT CK_BusinessAuditLog_Changed CHECK (ChangedFields IS NULL OR ISJSON(ChangedFields) = 1),
    CONSTRAINT CK_BusinessAuditLog_Old CHECK (OldValues IS NULL OR ISJSON(OldValues) = 1),
    CONSTRAINT CK_BusinessAuditLog_New CHECK (NewValues IS NULL OR ISJSON(NewValues) = 1)
);
GO
CREATE INDEX IX_BusinessAuditLog_Entity ON Logging.BusinessAuditLog (TenantId, Module, EntityType, EntityId, ChangedAt);
CREATE INDEX IX_BusinessAuditLog_Correlation ON Logging.BusinessAuditLog (CorrelationId);
GO

CREATE TABLE Logging.SecurityEventLog
(
    SecurityEventLogId  BIGINT IDENTITY(1,1) NOT NULL,
    TenantId            INT            NULL,
    UserId              BIGINT         NULL,
    UserName            NVARCHAR(100)  NULL,
    EventType           VARCHAR(50)    NOT NULL,  -- LoginSucceeded, LoginFailed, LockedOut, TokenRefreshed, TokenReuseDetected, Logout, PermissionDenied
    IsSuccess           BIT            NOT NULL,
    Detail              NVARCHAR(1000) NULL,
    ClientIp            VARCHAR(64)    NULL,
    UserAgent           NVARCHAR(400)  NULL,
    CorrelationId       VARCHAR(64)    NULL,
    OccurredAt          DATETIME2(3)   NOT NULL CONSTRAINT DF_SecurityEventLog_OccurredAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_SecurityEventLog PRIMARY KEY CLUSTERED (SecurityEventLogId)
);
GO
CREATE INDEX IX_SecurityEventLog_Tenant_Time ON Logging.SecurityEventLog (TenantId, OccurredAt);
CREATE INDEX IX_SecurityEventLog_Correlation ON Logging.SecurityEventLog (CorrelationId);
GO

CREATE TABLE Logging.ClientLog
(
    ClientLogId    BIGINT IDENTITY(1,1) NOT NULL,
    TenantId       INT            NULL,
    UserId         BIGINT         NULL,
    CorrelationId  VARCHAR(64)    NULL,
    Level          VARCHAR(20)    NOT NULL,
    Message        NVARCHAR(2000) NOT NULL,
    Url            NVARCHAR(1000) NULL,
    Detail         NVARCHAR(MAX)  NULL,
    OccurredAt     DATETIME2(3)   NOT NULL,
    ReceivedAt     DATETIME2(3)   NOT NULL CONSTRAINT DF_ClientLog_ReceivedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_ClientLog PRIMARY KEY CLUSTERED (ClientLogId),
    CONSTRAINT CK_ClientLog_Level CHECK (Level IN ('Debug', 'Information', 'Warning', 'Error'))
);
GO

/* Audit and security history is immutable: no updates or deletes, even by the application. */
CREATE TRIGGER Logging.TR_BusinessAuditLog_Immutable ON Logging.BusinessAuditLog
INSTEAD OF UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;
    THROW 53900, 'AUDIT_IMMUTABLE|Business audit history cannot be changed or deleted.', 1;
END;
GO

CREATE TRIGGER Logging.TR_SecurityEventLog_Immutable ON Logging.SecurityEventLog
INSTEAD OF UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;
    THROW 53901, 'AUDIT_IMMUTABLE|Security history cannot be changed or deleted.', 1;
END;
GO

/* Table types used by the background log writer for batch inserts. */
CREATE TYPE Logging.ApiExecutionLogType AS TABLE
(
    TenantId          INT            NULL,
    UserId            BIGINT         NULL,
    CorrelationId     VARCHAR(64)    NOT NULL,
    ApiName           NVARCHAR(200)  NOT NULL,
    ApiIdentifier     NVARCHAR(200)  NULL,
    ApiConfigVersion  INT            NULL,
    Module            NVARCHAR(50)   NULL,
    HttpMethod        VARCHAR(10)    NOT NULL,
    Path              NVARCHAR(400)  NOT NULL,
    QueryString       NVARCHAR(2000) NULL,
    RequestAt         DATETIME2(3)   NOT NULL,
    ResponseAt        DATETIME2(3)   NOT NULL,
    DurationMs        INT            NOT NULL,
    StatusCode        SMALLINT       NOT NULL,
    IsSuccess         BIT            NOT NULL,
    RequestPayload    NVARCHAR(MAX)  NULL,
    ErrorCode         NVARCHAR(100)  NULL,
    ErrorMessage      NVARCHAR(2000) NULL,
    ExceptionDetail   NVARCHAR(MAX)  NULL,
    ClientIp          VARCHAR(64)    NULL,
    UserAgent         NVARCHAR(400)  NULL
);
GO

CREATE TYPE Logging.DbExecutionLogType AS TABLE
(
    TenantId        INT              NULL,
    UserId          BIGINT           NULL,
    CorrelationId   VARCHAR(64)      NOT NULL,
    ProcedureName   NVARCHAR(256)    NOT NULL,
    OperationId     UNIQUEIDENTIFIER NOT NULL,
    ApiIdentifier   NVARCHAR(200)    NULL,
    Module          NVARCHAR(50)     NULL,
    StartedAt       DATETIME2(3)     NOT NULL,
    EndedAt         DATETIME2(3)     NOT NULL,
    DurationMs      INT              NOT NULL,
    RowsAffected    INT              NULL,
    IsSuccess       BIT              NOT NULL,
    SqlErrorNumber  INT              NULL,
    ErrorMessage    NVARCHAR(2000)   NULL
);
GO

GRANT EXECUTE ON TYPE::Logging.ApiExecutionLogType TO AmsAppRole;
GRANT EXECUTE ON TYPE::Logging.DbExecutionLogType TO AmsAppRole;
GO
