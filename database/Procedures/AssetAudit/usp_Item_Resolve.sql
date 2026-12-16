/*
  Reconciles one discrepancy while the campaign is under review (managers).
    Accepted      Noted; the asset record is left as it is.
    AssetUpdated  The asset record is moved to where, and to whom, it was found (Asset.usp_Asset_Move: Allocate or Transfer).
    SentToRepair  A damaged asset is put In repair with the condition found.
    MarkedLost    A missing asset is marked Lost.
    Registered    An unregistered find was registered as @AssetTag (register it in the asset register first).
*/
CREATE OR ALTER PROCEDURE AssetAudit.usp_Item_Resolve
    @Code            NVARCHAR(50),
    @ItemId          BIGINT,
    @Resolution      VARCHAR(16),
    @Notes           NVARCHAR(1000) = NULL,
    @AssetTag        NVARCHAR(60) = NULL,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @Resolution NOT IN ('Accepted', 'AssetUpdated', 'SentToRepair', 'MarkedLost', 'Registered')
        THROW 50717, 'INVALID_RESOLUTION|Resolution must be Accepted, AssetUpdated, SentToRepair, MarkedLost or Registered.', 1;

    BEGIN TRANSACTION;
    DECLARE @Id INT, @Status VARCHAR(16);
    SELECT @Id = CampaignId, @Status = Status FROM AssetAudit.Campaign WITH (UPDLOCK) WHERE TenantId = @TenantId AND Code = @Code;
    IF @Id IS NULL THROW 51701, 'CAMPAIGN_NOT_FOUND|The audit campaign does not exist.', 1;
    IF @Status <> 'UnderReview' THROW 52707, 'NOT_UNDER_REVIEW|Discrepancies are reconciled while the campaign is under review.', 1;

    DECLARE @Result VARCHAR(12), @HasDisc BIT, @AssetId BIGINT, @LocMis BIT, @OwnMis BIT, @Damaged BIT, @Condition VARCHAR(20),
            @FoundLocationId INT, @FoundUserId BIGINT, @Resolved VARCHAR(16), @NewAssetId BIGINT = NULL;
    SELECT @Result = Result, @HasDisc = HasDiscrepancy, @AssetId = AssetId, @LocMis = LocationMismatch, @OwnMis = OwnerMismatch, @Damaged = IsDamaged,
           @Condition = Condition, @FoundLocationId = FoundLocationId, @FoundUserId = FoundUserId, @Resolved = Resolution
    FROM AssetAudit.AuditItem WITH (UPDLOCK) WHERE ItemId = @ItemId AND CampaignId = @Id;
    IF @Result IS NULL THROW 51702, 'ITEM_NOT_FOUND|The item is not part of this campaign.', 1;
    IF @HasDisc = 0 THROW 52708, 'NO_DISCREPANCY|This item has no discrepancy to reconcile.', 1;
    IF @Resolved IS NOT NULL THROW 52709, 'ALREADY_RESOLVED|This discrepancy is already reconciled.', 1;

    DECLARE @Remarks NVARCHAR(500) = LEFT(CONCAT(N'Audit ', @Code, CASE WHEN @Notes IS NULL THEN N'' ELSE N': ' + @Notes END), 500);
    DECLARE @Tag NVARCHAR(60) = (SELECT AssetTag FROM Asset.vw_AssetRef WHERE AssetId = @AssetId AND TenantId = @TenantId);
    DECLARE @AssetStatus VARCHAR(20) = (SELECT Status FROM Asset.vw_AssetRef WHERE AssetId = @AssetId AND TenantId = @TenantId);

    IF @Resolution = 'AssetUpdated'
    BEGIN
        IF @AssetId IS NULL OR (@LocMis = 0 AND @OwnMis = 0)
            THROW 52710, 'NOTHING_TO_UPDATE|Only a location or owner difference can be applied to the asset record.', 1;
        DECLARE @ToLocation NVARCHAR(50) = CASE WHEN @LocMis = 1 THEN (SELECT Code FROM Core.Location WHERE LocationId = @FoundLocationId) END;
        DECLARE @ToUser NVARCHAR(100) = CASE WHEN @OwnMis = 1 THEN (SELECT UserName FROM Security.UserAccount WHERE UserId = @FoundUserId) END;
        DECLARE @MoveAction VARCHAR(20) = CASE WHEN @ToUser IS NOT NULL AND @AssetStatus = 'InStore' THEN 'Allocate' ELSE 'Transfer' END;
        EXEC Asset.usp_Asset_Move @AssetTag = @Tag, @Action = @MoveAction, @ToUserName = @ToUser, @ToLocationCode = @ToLocation, @Condition = @Condition,
            @Remarks = @Remarks, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    END
    ELSE IF @Resolution = 'SentToRepair'
    BEGIN
        IF @Damaged = 0 OR @AssetId IS NULL THROW 52711, 'NOT_DAMAGED|Only a damaged asset can be sent to repair from an audit.', 1;
        EXEC Asset.usp_Asset_Move @AssetTag = @Tag, @Action = 'StatusChange', @ToStatus = 'InRepair', @Condition = @Condition,
            @Remarks = @Remarks, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    END
    ELSE IF @Resolution = 'MarkedLost'
    BEGIN
        IF @Result <> 'Missing' THROW 52712, 'NOT_MISSING|Only a missing asset can be marked lost.', 1;
        EXEC Asset.usp_Asset_Move @AssetTag = @Tag, @Action = 'StatusChange', @ToStatus = 'Lost',
            @Remarks = @Remarks, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    END
    ELSE IF @Resolution = 'Registered'
    BEGIN
        IF @Result <> 'Unregistered' THROW 52713, 'NOT_UNREGISTERED|Only an unregistered find can be linked to a new asset.', 1;
        SET @NewAssetId = (SELECT AssetId FROM Asset.vw_AssetRef WHERE TenantId = @TenantId AND AssetTag = @AssetTag);
        IF @NewAssetId IS NULL THROW 50718, 'UNKNOWN_ASSET|Register the asset first, then enter its tag.', 1;
        IF EXISTS (SELECT 1 FROM AssetAudit.AuditItem WHERE CampaignId = @Id AND AssetId = @NewAssetId)
            THROW 52714, 'ASSET_ALREADY_IN_CAMPAIGN|That asset is already part of this campaign.', 1;
    END;

    UPDATE AssetAudit.AuditItem SET AssetId = ISNULL(@NewAssetId, AssetId), Resolution = @Resolution, ResolutionNotes = @Notes, ResolvedBy = @UserId, ResolvedAt = SYSUTCDATETIME() WHERE ItemId = @ItemId;

    DECLARE @New NVARCHAR(MAX) = (SELECT @ItemId AS itemId, ISNULL(@Tag, @AssetTag) AS assetTag, @Resolution AS resolution, @Notes AS notes FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Audit', @EntityType = N'Campaign', @EntityId = @Code, @Action = 'Update',
        @ChangedFields = N'["reconciliation"]', @OldValues = NULL, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
END;
GO
