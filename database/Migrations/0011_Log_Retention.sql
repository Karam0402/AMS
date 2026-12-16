/*
  Phase 3 step 3: log and audit screens, and retention clean-up.
  - Indexes for "newest first within a date range" on client logs and business audit
  - Logging.RetentionRun: one row per tenant per night, so the clean-up runs once and leaves a record
  - The audit and security immutability triggers now allow exactly one kind of delete: the retention clean-up,
    and only for rows older than the tenant's retention period. Updates are still refused, always.
*/
CREATE INDEX IX_ClientLog_Tenant_Time ON Logging.ClientLog (TenantId, OccurredAt) INCLUDE (Level);
CREATE INDEX IX_BusinessAuditLog_Tenant_Time ON Logging.BusinessAuditLog (TenantId, ChangedAt) INCLUDE (Module, EntityType, Action, ChangedBy);
CREATE INDEX IX_SecurityEventLog_Tenant_Type ON Logging.SecurityEventLog (TenantId, EventType, OccurredAt);
GO

CREATE TABLE Logging.RetentionRun
(
    RetentionRunId  BIGINT IDENTITY(1,1) NOT NULL,
    TenantId        INT           NOT NULL,  -- 0 = log rows recorded before sign-in (no tenant)
    RunDate         DATE          NOT NULL,  -- the tenant's local date
    StartedAt       DATETIME2(3)  NOT NULL CONSTRAINT DF_RetentionRun_StartedAt DEFAULT SYSUTCDATETIME(),
    EndedAt         DATETIME2(3)  NULL,
    ApiRows         BIGINT        NOT NULL CONSTRAINT DF_RetentionRun_Api DEFAULT 0,
    DbRows          BIGINT        NOT NULL CONSTRAINT DF_RetentionRun_Db DEFAULT 0,
    ClientRows      BIGINT        NOT NULL CONSTRAINT DF_RetentionRun_Client DEFAULT 0,
    SecurityRows    BIGINT        NOT NULL CONSTRAINT DF_RetentionRun_Security DEFAULT 0,
    AuditRows       BIGINT        NOT NULL CONSTRAINT DF_RetentionRun_Audit DEFAULT 0,
    Status          VARCHAR(20)   NOT NULL CONSTRAINT DF_RetentionRun_Status DEFAULT 'Running',
    ErrorMessage    NVARCHAR(2000) NULL,
    CONSTRAINT PK_RetentionRun PRIMARY KEY CLUSTERED (RetentionRunId),
    CONSTRAINT UQ_RetentionRun_Tenant_Date UNIQUE (TenantId, RunDate),
    CONSTRAINT CK_RetentionRun_Status CHECK (Status IN ('Running', 'Completed', 'Failed'))
);
GO

/*
  Deletes pass only when the retention procedure has set the purge flag on its own connection AND every row is
  past the tenant's retention period. Anyone else, including the database owner without the flag, gets an error.
*/
CREATE OR ALTER TRIGGER Logging.TR_BusinessAuditLog_Immutable ON Logging.BusinessAuditLog
INSTEAD OF UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted)
        THROW 53900, 'AUDIT_IMMUTABLE|Business audit history cannot be changed or deleted.', 1;
    IF ISNULL(CAST(SESSION_CONTEXT(N'AmsRetentionPurge') AS INT), 0) <> 1
        THROW 53900, 'AUDIT_IMMUTABLE|Business audit history cannot be changed or deleted.', 1;
    IF EXISTS (SELECT 1 FROM deleted d
               LEFT JOIN Core.TenantSetting s ON s.TenantId = d.TenantId
               WHERE d.ChangedAt >= DATEADD(DAY, -ISNULL(s.AuditRetentionDays, 2555), SYSUTCDATETIME()))
        THROW 53902, 'RETENTION_NOT_REACHED|Only audit rows older than the retention period can be removed.', 1;

    DELETE l FROM Logging.BusinessAuditLog l INNER JOIN deleted d ON d.BusinessAuditLogId = l.BusinessAuditLogId;
END;
GO

CREATE OR ALTER TRIGGER Logging.TR_SecurityEventLog_Immutable ON Logging.SecurityEventLog
INSTEAD OF UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted)
        THROW 53901, 'AUDIT_IMMUTABLE|Security history cannot be changed or deleted.', 1;
    IF ISNULL(CAST(SESSION_CONTEXT(N'AmsRetentionPurge') AS INT), 0) <> 1
        THROW 53901, 'AUDIT_IMMUTABLE|Security history cannot be changed or deleted.', 1;
    IF EXISTS (SELECT 1 FROM deleted d
               LEFT JOIN Core.TenantSetting s ON s.TenantId = d.TenantId
               WHERE d.OccurredAt >= DATEADD(DAY, -ISNULL(s.SecurityLogRetentionDays, 365), SYSUTCDATETIME()))
        THROW 53903, 'RETENTION_NOT_REACHED|Only security events older than the retention period can be removed.', 1;

    DELETE l FROM Logging.SecurityEventLog l INNER JOIN deleted d ON d.SecurityEventLogId = l.SecurityEventLogId;
END;
GO

INSERT INTO Security.Permission (Code, Module, Description)
SELECT v.Code, v.Module, v.Description
FROM (VALUES (N'Platform.Logs.Export', N'Platform', N'Download logs and audit history as CSV')) v (Code, Module, Description)
WHERE NOT EXISTS (SELECT 1 FROM Security.Permission p WHERE p.Code = v.Code);
GO
