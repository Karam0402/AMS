/*
  Sets an item's result by hand while the campaign is in progress (for example "found" without a readable label, or
  "missing" after a search). Managers or the campaign's auditors. @Result: Found, Missing or Pending.
*/
CREATE OR ALTER PROCEDURE AssetAudit.usp_Item_Set
    @Code            NVARCHAR(50),
    @ItemId          BIGINT,
    @Result          VARCHAR(12),
    @Condition       VARCHAR(20) = NULL,
    @LocationCode    NVARCHAR(50) = NULL,
    @FoundUserName   NVARCHAR(100) = NULL,
    @Notes           NVARCHAR(1000) = NULL,
    @ChecklistJson   NVARCHAR(MAX) = NULL,
    @CanManage       BIT = 0,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @Result NOT IN ('Found', 'Missing', 'Pending') THROW 50716, 'INVALID_RESULT|Result must be Found, Missing or Pending.', 1;
    EXEC Core.usp_Condition_Check @Condition = @Condition, @TenantId = @TenantId, @UserId = @UserId;
    IF @ChecklistJson IS NOT NULL AND ISJSON(@ChecklistJson) = 0 THROW 50715, 'INVALID_CHECKLIST|The checklist is not valid.', 1;
    DECLARE @LocationId INT = NULL, @FoundUserId BIGINT = NULL;
    IF @LocationCode IS NOT NULL
    BEGIN
        SET @LocationId = (SELECT LocationId FROM Core.Location WHERE TenantId = @TenantId AND Code = @LocationCode AND IsDeleted = 0);
        IF @LocationId IS NULL THROW 50704, 'UNKNOWN_LOCATION|The location does not exist.', 1;
    END;
    IF @FoundUserName IS NOT NULL
    BEGIN
        SET @FoundUserId = (SELECT UserId FROM Security.UserAccount WHERE TenantId = @TenantId AND NormalizedUserName = UPPER(@FoundUserName));
        IF @FoundUserId IS NULL THROW 50707, 'UNKNOWN_USER|The person does not exist.', 1;
    END;

    BEGIN TRANSACTION;
    DECLARE @Id INT, @Status VARCHAR(16), @Current VARCHAR(12);
    SELECT @Id = CampaignId, @Status = Status FROM AssetAudit.Campaign WITH (UPDLOCK) WHERE TenantId = @TenantId AND Code = @Code;
    IF @Id IS NULL THROW 51701, 'CAMPAIGN_NOT_FOUND|The audit campaign does not exist.', 1;
    IF @Status <> 'InProgress' THROW 52705, 'NOT_IN_PROGRESS|Results can be changed only while the campaign is in progress.', 1;
    IF @CanManage = 0 AND NOT EXISTS (SELECT 1 FROM AssetAudit.CampaignAuditor WHERE CampaignId = @Id AND UserId = @UserId)
        THROW 53702, 'NOT_AUDITOR|You are not an auditor of this campaign.', 1;
    SELECT @Current = Result FROM AssetAudit.AuditItem WITH (UPDLOCK) WHERE ItemId = @ItemId AND CampaignId = @Id;
    IF @Current IS NULL THROW 51702, 'ITEM_NOT_FOUND|The item is not part of this campaign.', 1;
    IF @Current = 'Unregistered' AND @Result <> 'Found'
        THROW 52706, 'UNREGISTERED_ITEM|An unregistered find cannot be marked missing or pending.', 1;

    IF @Result = 'Pending'
        UPDATE AssetAudit.AuditItem
        SET Result = 'Pending', ScanCount = 0, Condition = NULL, FoundLocationId = NULL, FoundUserId = NULL, ChecklistJson = NULL, Notes = @Notes, ScannedBy = NULL, ScannedAt = NULL
        WHERE ItemId = @ItemId;
    ELSE
        UPDATE AssetAudit.AuditItem
        SET Result = CASE WHEN Result = 'Unregistered' THEN Result ELSE @Result END,
            ScanCount = CASE WHEN @Result = 'Found' AND ScanCount = 0 THEN 1 WHEN @Result = 'Missing' THEN 0 ELSE ScanCount END,
            Condition = CASE WHEN @Result = 'Missing' THEN NULL ELSE ISNULL(@Condition, Condition) END,
            FoundLocationId = CASE WHEN @Result = 'Missing' THEN NULL ELSE @LocationId END,
            FoundUserId = CASE WHEN @Result = 'Missing' THEN NULL ELSE @FoundUserId END,
            ChecklistJson = ISNULL(@ChecklistJson, ChecklistJson), Notes = @Notes, ScannedBy = @UserId, ScannedAt = SYSUTCDATETIME()
        WHERE ItemId = @ItemId;

    UPDATE AssetAudit.AuditItem
    SET LocationMismatch = CASE WHEN AssetId IS NOT NULL AND FoundLocationId IS NOT NULL AND ISNULL(ExpectedLocationId, -1) <> FoundLocationId THEN 1 ELSE 0 END,
        OwnerMismatch = CASE WHEN AssetId IS NOT NULL AND FoundUserId IS NOT NULL AND ISNULL(ExpectedUserId, -1) <> FoundUserId THEN 1 ELSE 0 END,
        IsDamaged = CASE WHEN EXISTS (SELECT 1 FROM Core.Condition AS cn WHERE cn.TenantId = @TenantId AND cn.Code = AssetAudit.AuditItem.Condition AND cn.IsDamaged = 1) THEN 1 ELSE 0 END
    WHERE ItemId = @ItemId;
    COMMIT;
END;
GO
