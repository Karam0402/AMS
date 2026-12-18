/*
  Makes the assets in @LinkedAssetTags (a JSON array of tags) the linked (child) assets of @AssetId, and unlinks the others.
  An asset cannot be linked to itself or to one of its own parents. Called inside the caller's transaction.
  Returns nothing; throws 50433 UNKNOWN_LINKED_ASSET or 50434 LINK_LOOP.
*/
CREATE OR ALTER PROCEDURE Asset.usp_Asset_SetLinked
    @TenantId          INT,
    @AssetId           BIGINT,
    @LinkedAssetTags   NVARCHAR(MAX)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @LinkedAssetTags IS NULL RETURN;
    IF ISJSON(@LinkedAssetTags) = 0 OR LEFT(LTRIM(@LinkedAssetTags), 1) <> N'['
        THROW 50433, 'UNKNOWN_LINKED_ASSET|Linked assets must be a list of asset tags.', 1;

    DECLARE @Wanted TABLE (AssetTag NVARCHAR(60) PRIMARY KEY, AssetId BIGINT NULL);
    INSERT INTO @Wanted (AssetTag)
    SELECT DISTINCT CAST(j.value AS NVARCHAR(60)) FROM OPENJSON(@LinkedAssetTags) j WHERE j.type = 1;

    UPDATE w SET AssetId = a.AssetId
    FROM @Wanted w INNER JOIN Asset.Asset a ON a.TenantId = @TenantId AND a.AssetTag = w.AssetTag AND a.IsDeleted = 0;
    IF EXISTS (SELECT 1 FROM @Wanted WHERE AssetId IS NULL)
        THROW 50433, 'UNKNOWN_LINKED_ASSET|A linked asset does not exist.', 1;

    -- This asset and its parents, up the chain.
    DECLARE @Up TABLE (AssetId BIGINT PRIMARY KEY);
    WITH up AS (SELECT AssetId, ParentAssetId FROM Asset.Asset WHERE AssetId = @AssetId
                UNION ALL SELECT a.AssetId, a.ParentAssetId FROM Asset.Asset a INNER JOIN up ON a.AssetId = up.ParentAssetId)
    INSERT INTO @Up SELECT AssetId FROM up OPTION (MAXRECURSION 50);
    IF EXISTS (SELECT 1 FROM @Wanted w INNER JOIN @Up u ON u.AssetId = w.AssetId)
        THROW 50434, 'LINK_LOOP|An asset cannot be linked to itself or to an asset it is part of.', 1;

    UPDATE Asset.Asset SET ParentAssetId = NULL
    WHERE TenantId = @TenantId AND ParentAssetId = @AssetId AND AssetId NOT IN (SELECT AssetId FROM @Wanted);
    UPDATE a SET ParentAssetId = @AssetId
    FROM Asset.Asset a INNER JOIN @Wanted w ON w.AssetId = a.AssetId
    WHERE ISNULL(a.ParentAssetId, -1) <> @AssetId;
END;
GO
