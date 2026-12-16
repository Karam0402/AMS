/*
  Phase 6: Asset audit (physical verification).
  - AssetAudit.Campaign: an audit of the assets in one scope (everything, a location, a department, a category, one
    employee's assets, or a list of tags), with auditors, a checklist and the approval workflow
    Planned -> InProgress -> Verified | DiscrepancyFound -> UnderReview -> Approved -> Closed (Cancelled from Planned or InProgress;
    a reviewer can send it back to InProgress for a recount).
  - AssetAudit.CampaignAuditor: who may scan in a campaign.
  - AssetAudit.AuditItem: one expected asset (snapshot of where it should be when the campaign starts), or one found that was
    not expected (out of scope) or not registered at all. Holds the scan result, the checks (location, owner, condition,
    duplicate scans) and how each discrepancy was reconciled.
  Assets are read through Asset.vw_AssetRef; reconciliation changes an asset only through Asset.usp_Asset_Move.
*/
CREATE TABLE AssetAudit.Campaign
(
    CampaignId        INT IDENTITY(1,1) NOT NULL,
    TenantId          INT            NOT NULL,
    Code              NVARCHAR(50)   NOT NULL,
    Name              NVARCHAR(200)  NOT NULL,
    ScopeType         VARCHAR(12)    NOT NULL,
    ScopeCode         NVARCHAR(100)  NULL,   -- location, department or category code, or a user name
    ScopeTagsJson     NVARCHAR(MAX)  NULL,   -- ["AST-2026-00001", ...] when ScopeType = Assets
    PlannedStart      DATE           NOT NULL,
    PlannedEnd        DATE           NOT NULL,
    Instructions      NVARCHAR(2000) NULL,
    ChecklistJson     NVARCHAR(MAX)  NULL,   -- ["Label readable", "Asset clean", ...] asked for every asset scanned
    Status            VARCHAR(16)    NOT NULL CONSTRAINT DF_Campaign_Status DEFAULT 'Planned',
    StartedAt         DATETIME2(3)   NULL,
    SubmittedAt       DATETIME2(3)   NULL,
    ApprovedAt        DATETIME2(3)   NULL,
    ApprovedBy        BIGINT         NULL,
    ClosedAt          DATETIME2(3)   NULL,
    LastRemarks       NVARCHAR(1000) NULL,
    CreatedBy         BIGINT         NULL,
    CreatedAt         DATETIME2(3)   NOT NULL CONSTRAINT DF_Campaign_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy        BIGINT         NULL,
    ModifiedAt        DATETIME2(3)   NULL,
    RowVer            ROWVERSION     NOT NULL,
    CONSTRAINT PK_Campaign PRIMARY KEY CLUSTERED (CampaignId),
    CONSTRAINT UQ_Campaign_Tenant_Code UNIQUE (TenantId, Code),
    CONSTRAINT FK_Campaign_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_Campaign_ApprovedBy FOREIGN KEY (ApprovedBy) REFERENCES Security.UserAccount (UserId),
    CONSTRAINT CK_Campaign_Scope CHECK (ScopeType IN ('All', 'Location', 'Department', 'Category', 'Employee', 'Assets')),
    CONSTRAINT CK_Campaign_Status CHECK (Status IN ('Planned', 'InProgress', 'Verified', 'DiscrepancyFound', 'UnderReview', 'Approved', 'Closed', 'Cancelled')),
    CONSTRAINT CK_Campaign_Dates CHECK (PlannedEnd >= PlannedStart),
    CONSTRAINT CK_Campaign_Tags CHECK (ScopeTagsJson IS NULL OR ISJSON(ScopeTagsJson) = 1),
    CONSTRAINT CK_Campaign_Checklist CHECK (ChecklistJson IS NULL OR ISJSON(ChecklistJson) = 1)
);
GO
CREATE INDEX IX_Campaign_Tenant_Status ON AssetAudit.Campaign (TenantId, Status, PlannedStart);
GO

CREATE TABLE AssetAudit.CampaignAuditor
(
    CampaignId  INT     NOT NULL,
    TenantId    INT     NOT NULL,
    UserId      BIGINT  NOT NULL,
    CONSTRAINT PK_CampaignAuditor PRIMARY KEY CLUSTERED (CampaignId, UserId),
    CONSTRAINT FK_CampaignAuditor_Campaign FOREIGN KEY (CampaignId) REFERENCES AssetAudit.Campaign (CampaignId) ON DELETE CASCADE,
    CONSTRAINT FK_CampaignAuditor_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_CampaignAuditor_User FOREIGN KEY (UserId) REFERENCES Security.UserAccount (UserId)
);
GO
CREATE INDEX IX_CampaignAuditor_User ON AssetAudit.CampaignAuditor (TenantId, UserId);
GO

CREATE TABLE AssetAudit.AuditItem
(
    ItemId                BIGINT IDENTITY(1,1) NOT NULL,
    TenantId              INT            NOT NULL,
    CampaignId            INT            NOT NULL,
    AssetId               BIGINT         NULL,     -- NULL for an unregistered asset
    InScope               BIT            NOT NULL CONSTRAINT DF_AuditItem_InScope DEFAULT 1,
    ExpectedLocationId    INT            NULL,
    ExpectedDepartmentId  INT            NULL,
    ExpectedUserId        BIGINT         NULL,
    ExpectedStatus        VARCHAR(20)    NULL,
    Result                VARCHAR(12)    NOT NULL CONSTRAINT DF_AuditItem_Result DEFAULT 'Pending',
    ScannedCode           NVARCHAR(100)  NULL,
    Description           NVARCHAR(200)  NULL,     -- what an unregistered asset looks like
    FoundLocationId       INT            NULL,
    FoundUserId           BIGINT         NULL,
    Condition             VARCHAR(20)    NULL,
    ScanCount             INT            NOT NULL CONSTRAINT DF_AuditItem_ScanCount DEFAULT 0,
    ChecklistJson         NVARCHAR(MAX)  NULL,     -- [{"item":"Label readable","done":true}, ...]
    Notes                 NVARCHAR(1000) NULL,
    LocationMismatch      BIT            NOT NULL CONSTRAINT DF_AuditItem_LocMis DEFAULT 0,
    OwnerMismatch         BIT            NOT NULL CONSTRAINT DF_AuditItem_OwnMis DEFAULT 0,
    IsDamaged             BIT            NOT NULL CONSTRAINT DF_AuditItem_Damaged DEFAULT 0,
    HasDiscrepancy        AS (CONVERT(BIT, CASE WHEN Result IN ('Missing', 'Unregistered') OR InScope = 0 OR LocationMismatch = 1 OR OwnerMismatch = 1 OR IsDamaged = 1 OR ScanCount > 1 THEN 1 ELSE 0 END)) PERSISTED,
    ScannedBy             BIGINT         NULL,
    ScannedAt             DATETIME2(3)   NULL,
    Resolution            VARCHAR(16)    NULL,
    ResolutionNotes       NVARCHAR(1000) NULL,
    ResolvedBy            BIGINT         NULL,
    ResolvedAt            DATETIME2(3)   NULL,
    RowVer                ROWVERSION     NOT NULL,
    CONSTRAINT PK_AuditItem PRIMARY KEY CLUSTERED (ItemId),
    CONSTRAINT FK_AuditItem_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_AuditItem_Campaign FOREIGN KEY (CampaignId) REFERENCES AssetAudit.Campaign (CampaignId) ON DELETE CASCADE,
    CONSTRAINT FK_AuditItem_Asset FOREIGN KEY (AssetId) REFERENCES Asset.Asset (AssetId),
    CONSTRAINT FK_AuditItem_FoundLocation FOREIGN KEY (FoundLocationId) REFERENCES Core.Location (LocationId),
    CONSTRAINT FK_AuditItem_FoundUser FOREIGN KEY (FoundUserId) REFERENCES Security.UserAccount (UserId),
    CONSTRAINT FK_AuditItem_ScannedBy FOREIGN KEY (ScannedBy) REFERENCES Security.UserAccount (UserId),
    CONSTRAINT CK_AuditItem_Result CHECK (Result IN ('Pending', 'Found', 'Missing', 'Unregistered')),
    CONSTRAINT CK_AuditItem_Condition CHECK (Condition IS NULL OR Condition IN ('New', 'Good', 'Fair', 'Poor', 'Damaged')),
    CONSTRAINT CK_AuditItem_Resolution CHECK (Resolution IS NULL OR Resolution IN ('Accepted', 'AssetUpdated', 'SentToRepair', 'MarkedLost', 'Registered')),
    CONSTRAINT CK_AuditItem_Checklist CHECK (ChecklistJson IS NULL OR ISJSON(ChecklistJson) = 1),
    CONSTRAINT CK_AuditItem_Asset CHECK ((Result = 'Unregistered' AND AssetId IS NULL) OR (Result <> 'Unregistered' AND AssetId IS NOT NULL) OR Resolution = 'Registered')
);
GO
-- An asset appears once per campaign.
CREATE UNIQUE INDEX UX_AuditItem_Campaign_Asset ON AssetAudit.AuditItem (CampaignId, AssetId) WHERE AssetId IS NOT NULL;
CREATE INDEX IX_AuditItem_Campaign_Result ON AssetAudit.AuditItem (TenantId, CampaignId, Result) INCLUDE (HasDiscrepancy, Resolution);
CREATE INDEX IX_AuditItem_Asset ON AssetAudit.AuditItem (TenantId, AssetId) WHERE AssetId IS NOT NULL;
GO

ALTER SECURITY POLICY Security.TenantIsolationPolicy
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON AssetAudit.Campaign,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON AssetAudit.Campaign,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON AssetAudit.CampaignAuditor,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON AssetAudit.CampaignAuditor,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON AssetAudit.AuditItem,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON AssetAudit.AuditItem;
GO

MERGE Security.Permission AS target
USING (VALUES
    (N'Audit.Campaigns.Read',     N'Audit', N'View asset audit campaigns, results and discrepancies'),
    (N'Audit.Campaigns.Manage',   N'Audit', N'Plan, start and cancel audit campaigns, review and reconcile discrepancies'),
    (N'Audit.Campaigns.Conduct',  N'Audit', N'Scan and verify assets in campaigns you are an auditor of'),
    (N'Audit.Campaigns.Approve',  N'Audit', N'Approve and close audit campaigns')
) AS source (Code, Module, Description)
ON target.Code = source.Code
WHEN MATCHED THEN UPDATE SET Module = source.Module, Description = source.Description, IsActive = 1
WHEN NOT MATCHED THEN INSERT (Code, Module, Description) VALUES (source.Code, source.Module, source.Description);
GO
