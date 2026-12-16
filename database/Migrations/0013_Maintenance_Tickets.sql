/*
  Phase 5: Maintenance and tickets.
  - Maintenance.Plan: preventive maintenance for one asset on a schedule (daily, weekly, monthly, quarterly, yearly,
    every N of them), with a checklist, a technician and an estimate. A background job turns due plans into work orders
    LeadDays before the due date and moves NextDueDate on.
  - Maintenance.WorkOrder: preventive (from a plan) or corrective (by hand or from a ticket). Holds the checklist results,
    costs, downtime and status Open -> InProgress <-> OnHold -> Completed, or Cancelled.
  - Ticket.Category, Ticket.SlaPolicy (response and resolution minutes per priority; built-in defaults apply when a tenant
    has no row), Ticket.WorkflowTransition (which status changes are allowed; built-in defaults when a tenant has none).
  - Ticket.Ticket with SLA due times, escalation level, reopen count and root cause; Ticket.TicketComment;
    Ticket.TicketEvent (the ticket's history).
  Asset references point at Asset.Asset; procedures read assets through Asset.vw_AssetRef.
*/
CREATE TABLE Maintenance.[Plan]
(
    PlanId            INT IDENTITY(1,1) NOT NULL,
    TenantId          INT            NOT NULL,
    Code              NVARCHAR(50)   NOT NULL,
    Name              NVARCHAR(200)  NOT NULL,
    AssetId           BIGINT         NOT NULL,
    Frequency         VARCHAR(10)    NOT NULL,
    IntervalCount     SMALLINT       NOT NULL CONSTRAINT DF_Plan_Interval DEFAULT 1,
    StartDate         DATE           NOT NULL,
    NextDueDate       DATE           NOT NULL,
    NextOccurrence    INT            NOT NULL CONSTRAINT DF_Plan_NextOccurrence DEFAULT 0,  -- NextDueDate = occurrence N counted from StartDate (no month-end drift)
    LeadDays          SMALLINT       NOT NULL CONSTRAINT DF_Plan_LeadDays DEFAULT 0,
    Priority          VARCHAR(10)    NOT NULL CONSTRAINT DF_Plan_Priority DEFAULT 'Medium',
    AssignedUserId    BIGINT         NULL,
    EstimatedMinutes  INT            NULL,
    EstimatedCost     DECIMAL(18,2)  NULL,
    Instructions      NVARCHAR(2000) NULL,
    ChecklistJson     NVARCHAR(MAX)  NULL,  -- ["Check oil", "Replace filter", ...]
    IsActive          BIT            NOT NULL CONSTRAINT DF_Plan_IsActive DEFAULT 1,
    LastGeneratedAt   DATETIME2(3)   NULL,
    CreatedBy         BIGINT         NULL,
    CreatedAt         DATETIME2(3)   NOT NULL CONSTRAINT DF_Plan_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy        BIGINT         NULL,
    ModifiedAt        DATETIME2(3)   NULL,
    RowVer            ROWVERSION     NOT NULL,
    CONSTRAINT PK_Plan PRIMARY KEY CLUSTERED (PlanId),
    CONSTRAINT UQ_Plan_Tenant_Code UNIQUE (TenantId, Code),
    CONSTRAINT FK_Plan_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_Plan_Asset FOREIGN KEY (AssetId) REFERENCES Asset.Asset (AssetId),
    CONSTRAINT FK_Plan_User FOREIGN KEY (AssignedUserId) REFERENCES Security.UserAccount (UserId),
    CONSTRAINT CK_Plan_Frequency CHECK (Frequency IN ('Daily', 'Weekly', 'Monthly', 'Quarterly', 'Yearly')),
    CONSTRAINT CK_Plan_Interval CHECK (IntervalCount BETWEEN 1 AND 365),
    CONSTRAINT CK_Plan_LeadDays CHECK (LeadDays BETWEEN 0 AND 90),
    CONSTRAINT CK_Plan_Priority CHECK (Priority IN ('Critical', 'High', 'Medium', 'Low')),
    CONSTRAINT CK_Plan_Checklist CHECK (ChecklistJson IS NULL OR ISJSON(ChecklistJson) = 1)
);
GO
CREATE INDEX IX_Plan_Tenant_Due ON Maintenance.[Plan] (TenantId, IsActive, NextDueDate);
CREATE INDEX IX_Plan_Tenant_Asset ON Maintenance.[Plan] (TenantId, AssetId);
GO

CREATE TABLE Ticket.Category
(
    CategoryId        INT IDENTITY(1,1) NOT NULL,
    TenantId          INT            NOT NULL,
    Code              NVARCHAR(50)   NOT NULL,
    Name              NVARCHAR(200)  NOT NULL,
    DefaultPriority   VARCHAR(10)    NOT NULL CONSTRAINT DF_TicketCategory_Priority DEFAULT 'Medium',
    DefaultAssigneeId BIGINT         NULL,
    EscalationUserId  BIGINT         NULL,
    Description       NVARCHAR(500)  NULL,
    IsActive          BIT            NOT NULL CONSTRAINT DF_TicketCategory_IsActive DEFAULT 1,
    CreatedBy         BIGINT         NULL,
    CreatedAt         DATETIME2(3)   NOT NULL CONSTRAINT DF_TicketCategory_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy        BIGINT         NULL,
    ModifiedAt        DATETIME2(3)   NULL,
    RowVer            ROWVERSION     NOT NULL,
    CONSTRAINT PK_TicketCategory PRIMARY KEY CLUSTERED (CategoryId),
    CONSTRAINT UQ_TicketCategory_Tenant_Code UNIQUE (TenantId, Code),
    CONSTRAINT FK_TicketCategory_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_TicketCategory_Assignee FOREIGN KEY (DefaultAssigneeId) REFERENCES Security.UserAccount (UserId),
    CONSTRAINT FK_TicketCategory_Escalation FOREIGN KEY (EscalationUserId) REFERENCES Security.UserAccount (UserId),
    CONSTRAINT CK_TicketCategory_Priority CHECK (DefaultPriority IN ('Critical', 'High', 'Medium', 'Low'))
);
GO

CREATE TABLE Ticket.SlaPolicy
(
    TenantId           INT          NOT NULL,
    Priority           VARCHAR(10)  NOT NULL,
    ResponseMinutes    INT          NOT NULL,
    ResolutionMinutes  INT          NOT NULL,
    ModifiedBy         BIGINT       NULL,
    ModifiedAt         DATETIME2(3) NOT NULL CONSTRAINT DF_SlaPolicy_ModifiedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_SlaPolicy PRIMARY KEY CLUSTERED (TenantId, Priority),
    CONSTRAINT FK_SlaPolicy_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT CK_SlaPolicy_Priority CHECK (Priority IN ('Critical', 'High', 'Medium', 'Low')),
    CONSTRAINT CK_SlaPolicy_Minutes CHECK (ResponseMinutes BETWEEN 5 AND 43200 AND ResolutionMinutes BETWEEN 15 AND 525600 AND ResponseMinutes <= ResolutionMinutes)
);
GO

CREATE TABLE Ticket.WorkflowTransition
(
    TenantId    INT          NOT NULL,
    FromStatus  VARCHAR(12)  NOT NULL,
    ToStatus    VARCHAR(12)  NOT NULL,
    CONSTRAINT PK_WorkflowTransition PRIMARY KEY CLUSTERED (TenantId, FromStatus, ToStatus),
    CONSTRAINT FK_WorkflowTransition_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT CK_WorkflowTransition_Status CHECK (
        FromStatus IN ('New', 'Assigned', 'InProgress', 'OnHold', 'Resolved', 'Closed')
        AND ToStatus IN ('New', 'Assigned', 'InProgress', 'OnHold', 'Resolved', 'Closed')
        AND FromStatus <> ToStatus)
);
GO

CREATE TABLE Ticket.Ticket
(
    TicketId           BIGINT IDENTITY(1,1) NOT NULL,
    TenantId           INT            NOT NULL,
    TicketNo           NVARCHAR(60)   NOT NULL,
    Title              NVARCHAR(200)  NOT NULL,
    Description        NVARCHAR(4000) NULL,
    CategoryId         INT            NOT NULL,
    Priority           VARCHAR(10)    NOT NULL,
    Severity           VARCHAR(2)     NOT NULL CONSTRAINT DF_Ticket_Severity DEFAULT 'S3',
    Status             VARCHAR(12)    NOT NULL CONSTRAINT DF_Ticket_Status DEFAULT 'New',
    AssetId            BIGINT         NULL,
    ReportedByUserId   BIGINT         NULL,
    AssignedUserId     BIGINT         NULL,
    EscalatedToUserId  BIGINT         NULL,
    ResponseDueAt      DATETIME2(3)   NOT NULL,
    ResolutionDueAt    DATETIME2(3)   NOT NULL,
    FirstRespondedAt   DATETIME2(3)   NULL,
    ResolvedAt         DATETIME2(3)   NULL,
    ClosedAt           DATETIME2(3)   NULL,
    OnHoldSince        DATETIME2(3)   NULL,
    OnHoldMinutes      INT            NOT NULL CONSTRAINT DF_Ticket_OnHold DEFAULT 0,
    ReopenCount        INT            NOT NULL CONSTRAINT DF_Ticket_Reopen DEFAULT 0,
    EscalationLevel    TINYINT        NOT NULL CONSTRAINT DF_Ticket_Escalation DEFAULT 0,
    EscalatedAt        DATETIME2(3)   NULL,
    RootCause          NVARCHAR(2000) NULL,
    Resolution         NVARCHAR(2000) NULL,
    CreatedBy          BIGINT         NULL,
    CreatedAt          DATETIME2(3)   NOT NULL CONSTRAINT DF_Ticket_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy         BIGINT         NULL,
    ModifiedAt         DATETIME2(3)   NULL,
    RowVer             ROWVERSION     NOT NULL,
    CONSTRAINT PK_Ticket PRIMARY KEY CLUSTERED (TicketId),
    CONSTRAINT UQ_Ticket_Tenant_No UNIQUE (TenantId, TicketNo),
    CONSTRAINT FK_Ticket_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_Ticket_Category FOREIGN KEY (CategoryId) REFERENCES Ticket.Category (CategoryId),
    CONSTRAINT FK_Ticket_Asset FOREIGN KEY (AssetId) REFERENCES Asset.Asset (AssetId),
    CONSTRAINT FK_Ticket_Reporter FOREIGN KEY (ReportedByUserId) REFERENCES Security.UserAccount (UserId),
    CONSTRAINT FK_Ticket_Assignee FOREIGN KEY (AssignedUserId) REFERENCES Security.UserAccount (UserId),
    CONSTRAINT FK_Ticket_EscalatedTo FOREIGN KEY (EscalatedToUserId) REFERENCES Security.UserAccount (UserId),
    CONSTRAINT CK_Ticket_Priority CHECK (Priority IN ('Critical', 'High', 'Medium', 'Low')),
    CONSTRAINT CK_Ticket_Severity CHECK (Severity IN ('S1', 'S2', 'S3', 'S4')),
    CONSTRAINT CK_Ticket_Status CHECK (Status IN ('New', 'Assigned', 'InProgress', 'OnHold', 'Resolved', 'Closed')),
    CONSTRAINT CK_Ticket_Escalation CHECK (EscalationLevel BETWEEN 0 AND 3)
);
GO
CREATE INDEX IX_Ticket_Tenant_Status ON Ticket.Ticket (TenantId, Status, ResolutionDueAt) INCLUDE (Priority, AssignedUserId, EscalationLevel);
CREATE INDEX IX_Ticket_Tenant_Asset ON Ticket.Ticket (TenantId, AssetId) WHERE AssetId IS NOT NULL;
CREATE INDEX IX_Ticket_Tenant_Reporter ON Ticket.Ticket (TenantId, ReportedByUserId);
CREATE INDEX IX_Ticket_Tenant_Assignee ON Ticket.Ticket (TenantId, AssignedUserId) WHERE AssignedUserId IS NOT NULL;
CREATE INDEX IX_Ticket_Tenant_Created ON Ticket.Ticket (TenantId, CreatedAt);
GO

CREATE TABLE Ticket.TicketComment
(
    CommentId   BIGINT IDENTITY(1,1) NOT NULL,
    TenantId    INT            NOT NULL,
    TicketId    BIGINT         NOT NULL,
    Body        NVARCHAR(4000) NOT NULL,
    IsInternal  BIT            NOT NULL CONSTRAINT DF_TicketComment_Internal DEFAULT 0,
    CreatedBy   BIGINT         NULL,
    CreatedAt   DATETIME2(3)   NOT NULL CONSTRAINT DF_TicketComment_CreatedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_TicketComment PRIMARY KEY CLUSTERED (CommentId),
    CONSTRAINT FK_TicketComment_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_TicketComment_Ticket FOREIGN KEY (TicketId) REFERENCES Ticket.Ticket (TicketId)
);
GO
CREATE INDEX IX_TicketComment_Ticket ON Ticket.TicketComment (TenantId, TicketId, CommentId);
GO

CREATE TABLE Ticket.TicketEvent
(
    EventId     BIGINT IDENTITY(1,1) NOT NULL,
    TenantId    INT           NOT NULL,
    TicketId    BIGINT        NOT NULL,
    EventType   VARCHAR(20)   NOT NULL,
    FromStatus  VARCHAR(12)   NULL,
    ToStatus    VARCHAR(12)   NULL,
    FromUserId  BIGINT        NULL,
    ToUserId    BIGINT        NULL,
    Remarks     NVARCHAR(500) NULL,
    CreatedBy   BIGINT        NULL,
    CreatedAt   DATETIME2(3)  NOT NULL CONSTRAINT DF_TicketEvent_CreatedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_TicketEvent PRIMARY KEY CLUSTERED (EventId),
    CONSTRAINT FK_TicketEvent_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_TicketEvent_Ticket FOREIGN KEY (TicketId) REFERENCES Ticket.Ticket (TicketId),
    CONSTRAINT CK_TicketEvent_Type CHECK (EventType IN ('Created', 'Assigned', 'StatusChanged', 'Reopened', 'Escalated', 'Updated', 'WorkOrderCreated'))
);
GO
CREATE INDEX IX_TicketEvent_Ticket ON Ticket.TicketEvent (TenantId, TicketId, EventId);
GO

CREATE TABLE Maintenance.WorkOrder
(
    WorkOrderId      BIGINT IDENTITY(1,1) NOT NULL,
    TenantId         INT            NOT NULL,
    WorkOrderNo      NVARCHAR(60)   NOT NULL,
    WorkType         VARCHAR(12)    NOT NULL,
    PlanId           INT            NULL,
    AssetId          BIGINT         NOT NULL,
    TicketId         BIGINT         NULL,
    Title            NVARCHAR(200)  NOT NULL,
    Description      NVARCHAR(2000) NULL,
    Priority         VARCHAR(10)    NOT NULL CONSTRAINT DF_WorkOrder_Priority DEFAULT 'Medium',
    Status           VARCHAR(12)    NOT NULL CONSTRAINT DF_WorkOrder_Status DEFAULT 'Open',
    DueDate          DATE           NOT NULL,
    AssignedUserId   BIGINT         NULL,
    StartedAt        DATETIME2(3)   NULL,
    CompletedAt      DATETIME2(3)   NULL,
    DowntimeMinutes  INT            NULL,
    LaborCost        DECIMAL(18,2)  NULL,
    PartsCost        DECIMAL(18,2)  NULL,
    OtherCost        DECIMAL(18,2)  NULL,
    ChecklistJson    NVARCHAR(MAX)  NULL,  -- [{"item":"Check oil","done":true,"note":""}, ...]
    CompletionNotes  NVARCHAR(2000) NULL,
    CreatedBy        BIGINT         NULL,
    CreatedAt        DATETIME2(3)   NOT NULL CONSTRAINT DF_WorkOrder_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy       BIGINT         NULL,
    ModifiedAt       DATETIME2(3)   NULL,
    RowVer           ROWVERSION     NOT NULL,
    CONSTRAINT PK_WorkOrder PRIMARY KEY CLUSTERED (WorkOrderId),
    CONSTRAINT UQ_WorkOrder_Tenant_No UNIQUE (TenantId, WorkOrderNo),
    CONSTRAINT FK_WorkOrder_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_WorkOrder_Plan FOREIGN KEY (PlanId) REFERENCES Maintenance.[Plan] (PlanId),
    CONSTRAINT FK_WorkOrder_Asset FOREIGN KEY (AssetId) REFERENCES Asset.Asset (AssetId),
    CONSTRAINT FK_WorkOrder_Ticket FOREIGN KEY (TicketId) REFERENCES Ticket.Ticket (TicketId),
    CONSTRAINT FK_WorkOrder_User FOREIGN KEY (AssignedUserId) REFERENCES Security.UserAccount (UserId),
    CONSTRAINT CK_WorkOrder_Type CHECK (WorkType IN ('Preventive', 'Corrective')),
    CONSTRAINT CK_WorkOrder_Priority CHECK (Priority IN ('Critical', 'High', 'Medium', 'Low')),
    CONSTRAINT CK_WorkOrder_Status CHECK (Status IN ('Open', 'InProgress', 'OnHold', 'Completed', 'Cancelled')),
    CONSTRAINT CK_WorkOrder_Costs CHECK (ISNULL(LaborCost, 0) >= 0 AND ISNULL(PartsCost, 0) >= 0 AND ISNULL(OtherCost, 0) >= 0 AND ISNULL(DowntimeMinutes, 0) >= 0),
    CONSTRAINT CK_WorkOrder_Checklist CHECK (ChecklistJson IS NULL OR ISJSON(ChecklistJson) = 1)
);
GO
-- One generated work order per plan and due date, so a re-run of the job never duplicates.
CREATE UNIQUE INDEX UX_WorkOrder_Plan_Due ON Maintenance.WorkOrder (TenantId, PlanId, DueDate) WHERE PlanId IS NOT NULL;
CREATE INDEX IX_WorkOrder_Tenant_Status ON Maintenance.WorkOrder (TenantId, Status, DueDate) INCLUDE (AssignedUserId, Priority);
CREATE INDEX IX_WorkOrder_Tenant_Asset ON Maintenance.WorkOrder (TenantId, AssetId);
CREATE INDEX IX_WorkOrder_Tenant_Ticket ON Maintenance.WorkOrder (TenantId, TicketId) WHERE TicketId IS NOT NULL;
GO

ALTER SECURITY POLICY Security.TenantIsolationPolicy
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Maintenance.[Plan],
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Maintenance.[Plan],
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Maintenance.WorkOrder,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Maintenance.WorkOrder,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Ticket.Category,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Ticket.Category,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Ticket.SlaPolicy,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Ticket.SlaPolicy,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Ticket.WorkflowTransition,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Ticket.WorkflowTransition,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Ticket.Ticket,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Ticket.Ticket,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Ticket.TicketComment,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Ticket.TicketComment,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Ticket.TicketEvent,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Ticket.TicketEvent;
GO

/* Occurrence N (0 = the start date) of a schedule. Counting from the start date keeps the 31st on month ends instead of drifting. */
CREATE OR ALTER FUNCTION Maintenance.fn_Occurrence (@Start DATE, @Frequency VARCHAR(10), @Interval SMALLINT, @N INT)
RETURNS DATE
WITH SCHEMABINDING
AS
BEGIN
    RETURN CASE @Frequency
        WHEN 'Daily' THEN DATEADD(DAY, @N * @Interval, @Start)
        WHEN 'Weekly' THEN DATEADD(DAY, @N * @Interval * 7, @Start)
        WHEN 'Monthly' THEN DATEADD(MONTH, @N * @Interval, @Start)
        WHEN 'Quarterly' THEN DATEADD(MONTH, @N * @Interval * 3, @Start)
        WHEN 'Yearly' THEN DATEADD(YEAR, @N * @Interval, @Start)
    END;
END;
GO

/* Built-in SLA targets used when a tenant has not set its own (24x7 clock). */
CREATE OR ALTER FUNCTION Ticket.fn_SlaDefaults ()
RETURNS TABLE
AS
RETURN
    SELECT Priority, ResponseMinutes, ResolutionMinutes
    FROM (VALUES ('Critical', 30, 240), ('High', 60, 480), ('Medium', 240, 1440), ('Low', 480, 4320)) AS d (Priority, ResponseMinutes, ResolutionMinutes);
GO

/* Built-in workflow used when a tenant has not configured its own. */
CREATE OR ALTER FUNCTION Ticket.fn_WorkflowDefaults ()
RETURNS TABLE
AS
RETURN
    SELECT FromStatus, ToStatus
    FROM (VALUES
        ('New', 'Assigned'), ('New', 'InProgress'), ('New', 'OnHold'), ('New', 'Resolved'),
        ('Assigned', 'InProgress'), ('Assigned', 'OnHold'), ('Assigned', 'Resolved'),
        ('InProgress', 'Assigned'), ('InProgress', 'OnHold'), ('InProgress', 'Resolved'),
        ('OnHold', 'Assigned'), ('OnHold', 'InProgress'),
        ('Resolved', 'Closed'), ('Resolved', 'InProgress'),
        ('Closed', 'InProgress')
    ) AS d (FromStatus, ToStatus);
GO

MERGE Security.Permission AS target
USING (VALUES
    (N'Maintenance.WorkOrders.Read',                 N'Maintenance', N'View maintenance plans and work orders'),
    (N'Maintenance.Plans.Manage',          N'Maintenance', N'Create and change preventive maintenance plans'),
    (N'Maintenance.WorkOrders.Manage',     N'Maintenance', N'Create, assign and cancel work orders'),
    (N'Maintenance.WorkOrders.Execute',    N'Maintenance', N'Start, hold and complete work orders assigned to you, with checklist and costs'),
    (N'Ticket.Tickets.Raise',              N'Ticket',      N'Raise tickets and follow your own'),
    (N'Ticket.Tickets.Read',               N'Ticket',      N'View all tickets'),
    (N'Ticket.Tickets.Work',               N'Ticket',      N'Assign tickets, change their status, escalate and record root cause'),
    (N'Ticket.Settings.Manage',            N'Ticket',      N'Manage ticket categories, SLA targets and the workflow')
) AS source (Code, Module, Description)
ON target.Code = source.Code
WHEN MATCHED THEN UPDATE SET Module = source.Module, Description = source.Description, IsActive = 1
WHEN NOT MATCHED THEN INSERT (Code, Module, Description) VALUES (source.Code, source.Module, source.Description);
GO
