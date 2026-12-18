/*
  The same lifecycle step (Allocate, Transfer, Return or Dispose) for many assets at once, from the asset register's
  bulk action bar. @AssetTags is a JSON array of asset tags (at most 500). Every other parameter means what it means
  in Asset.usp_Asset_Move, which this calls once per asset, so the lifecycle rules, Transfer status, Vendor, Person CC
  (one CC email queued per asset) and the business audit are exactly those of a single move.
  Each asset is saved on its own: an asset whose current status does not allow the step, or that fails any other
  check, is skipped and reported, and the others are still saved.
  Result: one row per asset, in the order given (AssetTag, Ok, Code, Message, Status). Code and Message are the
  error of a skipped asset; Status is the asset's lifecycle state afterwards.
*/
CREATE OR ALTER PROCEDURE Asset.usp_Asset_MoveBulk
    @AssetTags        NVARCHAR(MAX),
    @Action           VARCHAR(20),
    @ToUserName       NVARCHAR(100) = NULL,
    @ToLocationCode   NVARCHAR(50) = NULL,
    @ToDepartmentCode NVARCHAR(50) = NULL,
    @Condition        VARCHAR(20) = NULL,
    @EffectiveDate    DATE = NULL,
    @Remarks          NVARCHAR(500) = NULL,
    @DisposalMethod   VARCHAR(20) = NULL,
    @DisposalValue    DECIMAL(18,2) = NULL,
    @ToStatusCode     NVARCHAR(50) = NULL,
    @VendorCode       NVARCHAR(50) = NULL,
    @CcUserNames      NVARCHAR(MAX) = NULL,
    @TenantId         INT,
    @UserId           BIGINT,
    @CorrelationId    VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @Action NOT IN ('Allocate', 'Return', 'Transfer', 'Dispose')
        THROW 50450, 'INVALID_BULK_ACTION|Bulk action must be Allocate, Return, Transfer or Dispose.', 1;
    IF @AssetTags IS NULL OR ISJSON(@AssetTags) <> 1 OR LEFT(LTRIM(@AssetTags), 1) <> N'['
        THROW 50451, 'INVALID_ASSET_LIST|Choose the assets as a list of asset tags.', 1;

    DECLARE @Item TABLE (Seq INT IDENTITY(1, 1) PRIMARY KEY, AssetTag NVARCHAR(60) NOT NULL, Ok BIT NULL, Code VARCHAR(60) NULL, Message NVARCHAR(400) NULL);
    INSERT INTO @Item (AssetTag)
    SELECT t.AssetTag
    FROM (SELECT UPPER(LTRIM(RTRIM(CAST(j.value AS NVARCHAR(60))))) AS AssetTag, MIN(CAST(j.[key] AS INT)) AS Pos
          FROM OPENJSON(@AssetTags) AS j
          WHERE j.type = 1 AND LTRIM(RTRIM(CAST(j.value AS NVARCHAR(60)))) <> N''
          GROUP BY UPPER(LTRIM(RTRIM(CAST(j.value AS NVARCHAR(60)))))) AS t
    ORDER BY t.Pos;

    IF NOT EXISTS (SELECT 1 FROM @Item) THROW 50451, 'INVALID_ASSET_LIST|Choose at least one asset.', 1;
    IF (SELECT COUNT(*) FROM @Item) > 500 THROW 50452, 'TOO_MANY_ASSETS|Choose at most 500 assets at a time.', 1;

    DECLARE @Seq INT = 0, @Tag NVARCHAR(60), @Error NVARCHAR(4000), @Bar INT;
    WHILE 1 = 1
    BEGIN
        SELECT TOP (1) @Seq = Seq, @Tag = AssetTag FROM @Item WHERE Seq > @Seq ORDER BY Seq;
        IF @@ROWCOUNT = 0 BREAK;
        BEGIN TRY
            EXEC Asset.usp_Asset_Move
                @AssetTag = @Tag, @Action = @Action, @ToUserName = @ToUserName, @ToLocationCode = @ToLocationCode,
                @ToDepartmentCode = @ToDepartmentCode, @Condition = @Condition, @EffectiveDate = @EffectiveDate, @Remarks = @Remarks,
                @DisposalMethod = @DisposalMethod, @DisposalValue = @DisposalValue, @ToStatusCode = @ToStatusCode,
                @VendorCode = @VendorCode, @CcUserNames = @CcUserNames, @Quiet = 1,
                @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
            UPDATE @Item SET Ok = 1 WHERE Seq = @Seq;
        END TRY
        BEGIN CATCH
            IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
            -- Our own errors read 'CODE|Message'; anything else is reported as it is.
            SELECT @Error = ERROR_MESSAGE(), @Bar = CHARINDEX(N'|', ERROR_MESSAGE());
            UPDATE @Item
            SET Ok = 0,
                Code = CASE WHEN @Bar > 1 AND @Bar <= 61 THEN LEFT(@Error, @Bar - 1) ELSE 'MOVE_FAILED' END,
                Message = LEFT(CASE WHEN @Bar > 1 AND @Bar <= 61 THEN SUBSTRING(@Error, @Bar + 1, 4000) ELSE @Error END, 400)
            WHERE Seq = @Seq;
        END CATCH;
    END;

    SELECT i.AssetTag, i.Ok, i.Code, i.Message, a.Status
    FROM @Item AS i
    LEFT JOIN Asset.Asset AS a ON a.TenantId = @TenantId AND a.AssetTag = i.AssetTag AND a.IsDeleted = 0
    ORDER BY i.Seq;
END;
GO
