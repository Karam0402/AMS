/*
  Records one scan (barcode, QR or typed tag/serial) in a campaign that is in progress. Managers or the campaign's auditors.
  Outcomes: Verified (expected asset found), AlreadyScanned (found before; nothing changed unless @ConfirmDuplicate = 1,
  which counts a second physical item with the same tag), OutOfScope (a registered asset that was not expected here),
  Unregistered (no asset has this tag or serial).
  @LocationCode / @FoundUserName are where and with whom the asset was found; left empty, that check is skipped.
  The QR code on labels holds the asset page address, so a scanned URL is reduced to the tag after its last slash.
*/
CREATE OR ALTER PROCEDURE AssetAudit.usp_Item_Scan
    @Code              NVARCHAR(50),
    @ScannedCode       NVARCHAR(400),
    @Condition         VARCHAR(20) = NULL,
    @LocationCode      NVARCHAR(50) = NULL,
    @FoundUserName     NVARCHAR(100) = NULL,
    @Notes             NVARCHAR(1000) = NULL,
    @ChecklistJson     NVARCHAR(MAX) = NULL,
    @Description       NVARCHAR(200) = NULL,
    @ConfirmDuplicate  BIT = 0,
    @CanManage         BIT = 0,
    @TenantId          INT,
    @UserId            BIGINT,
    @CorrelationId     VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    SET @ScannedCode = LTRIM(RTRIM(@ScannedCode));
    IF CHARINDEX(N'/', @ScannedCode) > 0
        SET @ScannedCode = RIGHT(@ScannedCode, CHARINDEX(N'/', REVERSE(@ScannedCode)) - 1);
    IF @ScannedCode = N'' OR LEN(@ScannedCode) > 100 THROW 50713, 'INVALID_CODE|Scan or type an asset tag or serial number.', 1;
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
    DECLARE @Id INT, @Status VARCHAR(16);
    SELECT @Id = CampaignId, @Status = Status FROM AssetAudit.Campaign WITH (UPDLOCK) WHERE TenantId = @TenantId AND Code = @Code;
    IF @Id IS NULL THROW 51701, 'CAMPAIGN_NOT_FOUND|The audit campaign does not exist.', 1;
    IF @Status <> 'InProgress' THROW 52705, 'NOT_IN_PROGRESS|Scanning is possible only while the campaign is in progress.', 1;
    IF @CanManage = 0 AND NOT EXISTS (SELECT 1 FROM AssetAudit.CampaignAuditor WHERE CampaignId = @Id AND UserId = @UserId)
        THROW 53702, 'NOT_AUDITOR|You are not an auditor of this campaign.', 1;

    DECLARE @AssetId BIGINT, @ItemId BIGINT, @Outcome VARCHAR(16), @Now DATETIME2(3) = SYSUTCDATETIME();
    SELECT TOP (1) @AssetId = AssetId FROM Asset.vw_AssetRef
    WHERE TenantId = @TenantId AND (AssetTag = @ScannedCode OR SerialNumber = @ScannedCode)
    ORDER BY CASE WHEN AssetTag = @ScannedCode THEN 0 ELSE 1 END;

    IF @AssetId IS NOT NULL
    BEGIN
        DECLARE @Count INT;
        SELECT @ItemId = ItemId, @Count = ScanCount FROM AssetAudit.AuditItem WITH (UPDLOCK) WHERE CampaignId = @Id AND AssetId = @AssetId;
        IF @ItemId IS NOT NULL AND @Count > 0 AND @ConfirmDuplicate = 0
            SET @Outcome = 'AlreadyScanned';
        ELSE IF @ItemId IS NOT NULL
        BEGIN
            UPDATE AssetAudit.AuditItem
            SET Result = 'Found', ScanCount = ScanCount + 1, ScannedCode = @ScannedCode, Condition = ISNULL(@Condition, Condition),
                FoundLocationId = ISNULL(@LocationId, FoundLocationId), FoundUserId = ISNULL(@FoundUserId, FoundUserId),
                Notes = ISNULL(@Notes, Notes), ChecklistJson = ISNULL(@ChecklistJson, ChecklistJson), ScannedBy = @UserId, ScannedAt = @Now
            WHERE ItemId = @ItemId;
            SET @Outcome = CASE WHEN @Count > 0 THEN 'Duplicate' WHEN EXISTS (SELECT 1 FROM AssetAudit.AuditItem WHERE ItemId = @ItemId AND InScope = 0) THEN 'OutOfScope' ELSE 'Verified' END;
        END
        ELSE
        BEGIN
            INSERT INTO AssetAudit.AuditItem (TenantId, CampaignId, AssetId, InScope, ExpectedLocationId, ExpectedDepartmentId, ExpectedUserId, ExpectedStatus,
                                              Result, ScannedCode, Condition, FoundLocationId, FoundUserId, ScanCount, ChecklistJson, Notes, ScannedBy, ScannedAt)
            SELECT @TenantId, @Id, a.AssetId, 0, a.LocationId, a.DepartmentId, a.AssignedUserId, a.Status,
                   'Found', @ScannedCode, @Condition, @LocationId, @FoundUserId, 1, @ChecklistJson, @Notes, @UserId, @Now
            FROM Asset.vw_AssetRef a WHERE a.AssetId = @AssetId AND a.TenantId = @TenantId;
            SET @ItemId = SCOPE_IDENTITY();
            SET @Outcome = 'OutOfScope';
        END;
    END
    ELSE
    BEGIN
        SELECT @ItemId = ItemId FROM AssetAudit.AuditItem WITH (UPDLOCK) WHERE CampaignId = @Id AND Result = 'Unregistered' AND ScannedCode = @ScannedCode;
        IF @ItemId IS NOT NULL AND @ConfirmDuplicate = 0
            SET @Outcome = 'AlreadyScanned';
        ELSE IF @ItemId IS NOT NULL
        BEGIN
            UPDATE AssetAudit.AuditItem SET ScanCount = ScanCount + 1, ScannedBy = @UserId, ScannedAt = @Now WHERE ItemId = @ItemId;
            SET @Outcome = 'Duplicate';
        END
        ELSE
        BEGIN
            INSERT INTO AssetAudit.AuditItem (TenantId, CampaignId, AssetId, InScope, Result, ScannedCode, Description, Condition, FoundLocationId, FoundUserId,
                                              ScanCount, ChecklistJson, Notes, ScannedBy, ScannedAt)
            VALUES (@TenantId, @Id, NULL, 0, 'Unregistered', @ScannedCode, @Description, @Condition, @LocationId, @FoundUserId, 1, @ChecklistJson, @Notes, @UserId, @Now);
            SET @ItemId = SCOPE_IDENTITY();
            SET @Outcome = 'Unregistered';
        END;
    END;

    UPDATE AssetAudit.AuditItem
    SET LocationMismatch = CASE WHEN AssetId IS NOT NULL AND FoundLocationId IS NOT NULL AND ISNULL(ExpectedLocationId, -1) <> FoundLocationId THEN 1 ELSE 0 END,
        OwnerMismatch = CASE WHEN AssetId IS NOT NULL AND FoundUserId IS NOT NULL AND ISNULL(ExpectedUserId, -1) <> FoundUserId THEN 1 ELSE 0 END,
        IsDamaged = CASE WHEN EXISTS (SELECT 1 FROM Core.Condition AS cn WHERE cn.TenantId = @TenantId AND cn.Code = AssetAudit.AuditItem.Condition AND cn.IsDamaged = 1) THEN 1 ELSE 0 END
    WHERE ItemId = @ItemId;
    COMMIT;

    SELECT @Outcome AS Outcome, @ItemId AS ItemId;
END;
GO
