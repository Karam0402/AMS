/*
  Creates or changes an audit campaign while it is Planned. Auditors (@AuditorsJson: ["jdoe", ...]) can also be changed
  while it is in progress. Scope: All, Location/Department/Category (code, everything below it is included),
  Employee (user name: assets assigned to that person), Assets (@ScopeTagsJson: ["AST-2026-00001", ...]).
*/
CREATE OR ALTER PROCEDURE AssetAudit.usp_Campaign_Save
    @Code            NVARCHAR(50),
    @Name            NVARCHAR(200),
    @ScopeType       VARCHAR(12),
    @ScopeCode       NVARCHAR(100) = NULL,
    @ScopeTagsJson   NVARCHAR(MAX) = NULL,
    @PlannedStart    DATE,
    @PlannedEnd      DATE,
    @Instructions    NVARCHAR(2000) = NULL,
    @ChecklistJson   NVARCHAR(MAX) = NULL,
    @AuditorsJson    NVARCHAR(MAX) = NULL,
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
    IF @ScopeType NOT IN ('All', 'Location', 'Department', 'Category', 'Employee', 'Assets')
        THROW 50701, 'INVALID_SCOPE|Scope must be All, Location, Department, Category, Employee or Assets.', 1;
    IF @PlannedEnd < @PlannedStart THROW 50702, 'INVALID_DATES|The end date must be on or after the start date.', 1;
    IF @ScopeType IN ('Location', 'Department', 'Category', 'Employee') AND @ScopeCode IS NULL
        THROW 50703, 'SCOPE_REQUIRED|Choose what to audit.', 1;
    IF @ScopeType = 'Assets' AND (@ScopeTagsJson IS NULL OR ISJSON(@ScopeTagsJson) = 0 OR NOT EXISTS (SELECT 1 FROM OPENJSON(@ScopeTagsJson)))
        THROW 50703, 'SCOPE_REQUIRED|List at least one asset tag.', 1;
    IF @ScopeType <> 'Assets' SET @ScopeTagsJson = NULL;
    IF @ScopeType = 'All' SET @ScopeCode = NULL;

    IF @ScopeType = 'Location' AND NOT EXISTS (SELECT 1 FROM Core.Location WHERE TenantId = @TenantId AND Code = @ScopeCode AND IsDeleted = 0)
        THROW 50704, 'UNKNOWN_LOCATION|The location does not exist.', 1;
    IF @ScopeType = 'Department' AND NOT EXISTS (SELECT 1 FROM Core.Department WHERE TenantId = @TenantId AND Code = @ScopeCode AND IsDeleted = 0)
        THROW 50705, 'UNKNOWN_DEPARTMENT|The department does not exist.', 1;
    IF @ScopeType = 'Category' AND NOT EXISTS (SELECT 1 FROM Asset.Category WHERE TenantId = @TenantId AND Code = @ScopeCode)
        THROW 50706, 'UNKNOWN_CATEGORY|The category does not exist.', 1;
    IF @ScopeType = 'Employee' AND NOT EXISTS (SELECT 1 FROM Security.UserAccount WHERE TenantId = @TenantId AND NormalizedUserName = UPPER(@ScopeCode))
        THROW 50707, 'UNKNOWN_USER|The employee does not exist.', 1;

    DECLARE @Auditors TABLE (UserName NVARCHAR(100) PRIMARY KEY, UserId BIGINT NULL);
    IF @AuditorsJson IS NOT NULL
    BEGIN
        IF ISJSON(@AuditorsJson) = 0 THROW 50708, 'INVALID_AUDITORS|The auditor list is not valid.', 1;
        INSERT INTO @Auditors (UserName) SELECT DISTINCT UPPER(LTRIM(RTRIM([value]))) FROM OPENJSON(@AuditorsJson) WHERE LTRIM(RTRIM([value])) <> N'';
        UPDATE a SET UserId = u.UserId FROM @Auditors a INNER JOIN Security.UserAccount u ON u.TenantId = @TenantId AND u.NormalizedUserName = a.UserName AND u.IsActive = 1;
        IF EXISTS (SELECT 1 FROM @Auditors WHERE UserId IS NULL)
        BEGIN
            DECLARE @Bad NVARCHAR(100) = (SELECT TOP (1) UserName FROM @Auditors WHERE UserId IS NULL);
            DECLARE @Msg NVARCHAR(400) = CONCAT(N'UNKNOWN_AUDITOR|', @Bad, N' is not an active user.');
            THROW 50709, @Msg, 1;
        END;
    END;

    BEGIN TRANSACTION;
    DECLARE @Id INT, @Status VARCHAR(16), @RowVer BINARY(8);
    SELECT @Id = CampaignId, @Status = Status, @RowVer = RowVer FROM AssetAudit.Campaign WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND Code = @Code;
    DECLARE @Created BIT = CASE WHEN @Id IS NULL THEN 1 ELSE 0 END;

    IF @Id IS NULL
    BEGIN
        INSERT INTO AssetAudit.Campaign (TenantId, Code, Name, ScopeType, ScopeCode, ScopeTagsJson, PlannedStart, PlannedEnd, Instructions, ChecklistJson, CreatedBy)
        VALUES (@TenantId, @Code, @Name, @ScopeType, @ScopeCode, @ScopeTagsJson, @PlannedStart, @PlannedEnd, @Instructions, @ChecklistJson, @UserId);
        SET @Id = SCOPE_IDENTITY();
    END
    ELSE
    BEGIN
        IF @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
            THROW 52701, 'CAMPAIGN_CHANGED|Someone else changed this campaign. Reload and try again.', 1;
        IF @Status = 'Planned'
            UPDATE AssetAudit.Campaign
            SET Name = @Name, ScopeType = @ScopeType, ScopeCode = @ScopeCode, ScopeTagsJson = @ScopeTagsJson, PlannedStart = @PlannedStart,
                PlannedEnd = @PlannedEnd, Instructions = @Instructions, ChecklistJson = @ChecklistJson, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
            WHERE CampaignId = @Id;
        ELSE IF @Status = 'InProgress'
            UPDATE AssetAudit.Campaign SET Name = @Name, PlannedEnd = @PlannedEnd, Instructions = @Instructions, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
            WHERE CampaignId = @Id;
        ELSE
            THROW 52702, 'CAMPAIGN_LOCKED|Only a planned or in-progress campaign can be changed.', 1;
    END;

    IF @AuditorsJson IS NOT NULL AND (@Created = 1 OR @Status IN ('Planned', 'InProgress'))
    BEGIN
        DELETE FROM AssetAudit.CampaignAuditor WHERE CampaignId = @Id AND UserId NOT IN (SELECT UserId FROM @Auditors);
        INSERT INTO AssetAudit.CampaignAuditor (CampaignId, TenantId, UserId)
        SELECT @Id, @TenantId, a.UserId FROM @Auditors a WHERE NOT EXISTS (SELECT 1 FROM AssetAudit.CampaignAuditor x WHERE x.CampaignId = @Id AND x.UserId = a.UserId);
    END;

    DECLARE @New NVARCHAR(MAX) = (SELECT Name, ScopeType, ScopeCode, PlannedStart, PlannedEnd FROM AssetAudit.Campaign WHERE CampaignId = @Id FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    DECLARE @Action VARCHAR(20) = CASE WHEN @Created = 1 THEN 'Create' ELSE 'Update' END;
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Audit', @EntityType = N'Campaign', @EntityId = @Code, @Action = @Action,
        @ChangedFields = NULL, @OldValues = NULL, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT @Created AS Created;
END;
GO
