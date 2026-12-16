/*
  One workflow step of a campaign.
    Start    Planned -> InProgress (managers). Takes a snapshot of every asset in scope (not disposed) and where it should be.
    Submit   InProgress -> Verified, or DiscrepancyFound when anything is missing, unexpected, moved, damaged or scanned twice.
             Assets not scanned become Missing. Managers or the campaign's auditors.
    Review   DiscrepancyFound -> UnderReview (managers), to reconcile each discrepancy.
    Approve  Verified, or UnderReview with every discrepancy reconciled -> Approved (approvers).
    Recount  Verified | DiscrepancyFound | UnderReview -> InProgress, with a reason; unreconciled missing assets go back to pending.
    Close    Approved -> Closed (approvers or managers).
    Cancel   Planned | InProgress -> Cancelled (managers), with a reason.
*/
CREATE OR ALTER PROCEDURE AssetAudit.usp_Campaign_Act
    @Code            NVARCHAR(50),
    @Action          VARCHAR(10),
    @Remarks         NVARCHAR(1000) = NULL,
    @CanManage       BIT = 0,
    @CanApprove      BIT = 0,
    @ExpectedRowVer  BINARY(8) = NULL,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @Action NOT IN ('Start', 'Submit', 'Review', 'Approve', 'Recount', 'Close', 'Cancel')
        THROW 50710, 'INVALID_ACTION|Action must be Start, Submit, Review, Approve, Recount, Close or Cancel.', 1;
    IF @Action IN ('Recount', 'Cancel') AND @Remarks IS NULL
        THROW 50711, 'REMARKS_REQUIRED|Give a reason.', 1;

    BEGIN TRANSACTION;
    DECLARE @Id INT, @Status VARCHAR(16), @RowVer BINARY(8), @ScopeType VARCHAR(12), @ScopeCode NVARCHAR(100), @Tags NVARCHAR(MAX);
    SELECT @Id = CampaignId, @Status = Status, @RowVer = RowVer, @ScopeType = ScopeType, @ScopeCode = ScopeCode, @Tags = ScopeTagsJson
    FROM AssetAudit.Campaign WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND Code = @Code;
    IF @Id IS NULL THROW 51701, 'CAMPAIGN_NOT_FOUND|The audit campaign does not exist.', 1;
    IF @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52701, 'CAMPAIGN_CHANGED|Someone else changed this campaign. Reload and try again.', 1;
    DECLARE @IsAuditor BIT = CASE WHEN EXISTS (SELECT 1 FROM AssetAudit.CampaignAuditor WHERE CampaignId = @Id AND UserId = @UserId) THEN 1 ELSE 0 END;

    IF (@Action IN ('Start', 'Review', 'Cancel') AND @CanManage = 0)
       OR (@Action = 'Submit' AND @CanManage = 0 AND @IsAuditor = 0)
       OR (@Action = 'Approve' AND @CanApprove = 0)
       OR (@Action IN ('Recount', 'Close') AND @CanManage = 0 AND @CanApprove = 0)
        THROW 53701, 'NOT_ALLOWED|You are not allowed to take this step.', 1;

    IF NOT ((@Action = 'Start' AND @Status = 'Planned')
         OR (@Action = 'Submit' AND @Status = 'InProgress')
         OR (@Action = 'Review' AND @Status = 'DiscrepancyFound')
         OR (@Action = 'Approve' AND @Status IN ('Verified', 'UnderReview'))
         OR (@Action = 'Recount' AND @Status IN ('Verified', 'DiscrepancyFound', 'UnderReview'))
         OR (@Action = 'Close' AND @Status = 'Approved')
         OR (@Action = 'Cancel' AND @Status IN ('Planned', 'InProgress')))
        THROW 52703, 'INVALID_TRANSITION|This step is not possible in the campaign''s current status.', 1;

    DECLARE @NewStatus VARCHAR(16), @Now DATETIME2(3) = SYSUTCDATETIME();

    IF @Action = 'Start'
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM AssetAudit.CampaignAuditor WHERE CampaignId = @Id)
            THROW 50712, 'AUDITORS_REQUIRED|Add at least one auditor before starting.', 1;
        CREATE TABLE #Scope (Id BIGINT PRIMARY KEY);
        IF @ScopeType = 'Location'
            WITH t AS (SELECT LocationId FROM Core.Location WHERE TenantId = @TenantId AND Code = @ScopeCode AND IsDeleted = 0
                       UNION ALL SELECT l.LocationId FROM Core.Location l INNER JOIN t ON l.ParentLocationId = t.LocationId WHERE l.TenantId = @TenantId AND l.IsDeleted = 0)
            INSERT INTO #Scope SELECT a.AssetId FROM Asset.vw_AssetRef a WHERE a.TenantId = @TenantId AND a.LocationId IN (SELECT LocationId FROM t) AND a.Status <> 'Disposed'
            OPTION (MAXRECURSION 20);
        ELSE IF @ScopeType = 'Department'
            WITH t AS (SELECT DepartmentId FROM Core.Department WHERE TenantId = @TenantId AND Code = @ScopeCode AND IsDeleted = 0
                       UNION ALL SELECT d.DepartmentId FROM Core.Department d INNER JOIN t ON d.ParentDepartmentId = t.DepartmentId WHERE d.TenantId = @TenantId AND d.IsDeleted = 0)
            INSERT INTO #Scope SELECT a.AssetId FROM Asset.vw_AssetRef a WHERE a.TenantId = @TenantId AND a.DepartmentId IN (SELECT DepartmentId FROM t) AND a.Status <> 'Disposed'
            OPTION (MAXRECURSION 20);
        ELSE IF @ScopeType = 'Category'
            WITH t AS (SELECT CategoryId FROM Asset.Category WHERE TenantId = @TenantId AND Code = @ScopeCode
                       UNION ALL SELECT c.CategoryId FROM Asset.Category c INNER JOIN t ON c.ParentCategoryId = t.CategoryId WHERE c.TenantId = @TenantId)
            INSERT INTO #Scope SELECT a.AssetId FROM Asset.vw_AssetRef a WHERE a.TenantId = @TenantId AND a.CategoryId IN (SELECT CategoryId FROM t) AND a.Status <> 'Disposed'
            OPTION (MAXRECURSION 20);
        ELSE IF @ScopeType = 'Employee'
            INSERT INTO #Scope SELECT a.AssetId FROM Asset.vw_AssetRef a
            INNER JOIN Security.UserAccount u ON u.UserId = a.AssignedUserId AND u.TenantId = @TenantId AND u.NormalizedUserName = UPPER(@ScopeCode)
            WHERE a.TenantId = @TenantId AND a.Status <> 'Disposed';
        ELSE IF @ScopeType = 'Assets'
            INSERT INTO #Scope SELECT DISTINCT a.AssetId FROM Asset.vw_AssetRef a
            WHERE a.TenantId = @TenantId AND a.Status <> 'Disposed' AND a.AssetTag IN (SELECT [value] FROM OPENJSON(@Tags));
        ELSE
            INSERT INTO #Scope SELECT a.AssetId FROM Asset.vw_AssetRef a WHERE a.TenantId = @TenantId AND a.Status <> 'Disposed';

        INSERT INTO AssetAudit.AuditItem (TenantId, CampaignId, AssetId, InScope, ExpectedLocationId, ExpectedDepartmentId, ExpectedUserId, ExpectedStatus)
        SELECT @TenantId, @Id, a.AssetId, 1, a.LocationId, a.DepartmentId, a.AssignedUserId, a.Status
        FROM Asset.vw_AssetRef a INNER JOIN #Scope s ON s.Id = a.AssetId
        WHERE a.TenantId = @TenantId;
        SELECT @NewStatus = 'InProgress';
        UPDATE AssetAudit.Campaign SET StartedAt = @Now WHERE CampaignId = @Id;
    END
    ELSE IF @Action = 'Submit'
    BEGIN
        UPDATE AssetAudit.AuditItem SET Result = 'Missing' WHERE CampaignId = @Id AND Result = 'Pending';
        SET @NewStatus = CASE WHEN EXISTS (SELECT 1 FROM AssetAudit.AuditItem WHERE CampaignId = @Id AND HasDiscrepancy = 1) THEN 'DiscrepancyFound' ELSE 'Verified' END;
        UPDATE AssetAudit.Campaign SET SubmittedAt = @Now WHERE CampaignId = @Id;
    END
    ELSE IF @Action = 'Review'
        SET @NewStatus = 'UnderReview';
    ELSE IF @Action = 'Approve'
    BEGIN
        IF EXISTS (SELECT 1 FROM AssetAudit.AuditItem WHERE CampaignId = @Id AND HasDiscrepancy = 1 AND Resolution IS NULL)
            THROW 52704, 'UNRESOLVED_DISCREPANCIES|Reconcile every discrepancy before approving.', 1;
        SET @NewStatus = 'Approved';
        UPDATE AssetAudit.Campaign SET ApprovedAt = @Now, ApprovedBy = @UserId WHERE CampaignId = @Id;
    END
    ELSE IF @Action = 'Recount'
    BEGIN
        UPDATE AssetAudit.AuditItem SET Result = 'Pending' WHERE CampaignId = @Id AND Result = 'Missing' AND Resolution IS NULL;
        SET @NewStatus = 'InProgress';
        UPDATE AssetAudit.Campaign SET SubmittedAt = NULL WHERE CampaignId = @Id;
    END
    ELSE IF @Action = 'Close'
    BEGIN
        SET @NewStatus = 'Closed';
        UPDATE AssetAudit.Campaign SET ClosedAt = @Now WHERE CampaignId = @Id;
    END
    ELSE
    BEGIN
        SET @NewStatus = 'Cancelled';
        UPDATE AssetAudit.Campaign SET ClosedAt = @Now WHERE CampaignId = @Id;
    END;

    UPDATE AssetAudit.Campaign SET Status = @NewStatus, LastRemarks = ISNULL(@Remarks, LastRemarks), ModifiedBy = @UserId, ModifiedAt = @Now WHERE CampaignId = @Id;

    DECLARE @Old NVARCHAR(MAX) = (SELECT @Status AS status FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    DECLARE @New NVARCHAR(MAX) = (SELECT @NewStatus AS status, @Action AS step, @Remarks AS remarks FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Audit', @EntityType = N'Campaign', @EntityId = @Code, @Action = 'StatusChange',
        @ChangedFields = N'["status"]', @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
END;
GO
