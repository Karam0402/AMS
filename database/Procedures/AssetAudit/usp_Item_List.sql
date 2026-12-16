/*
  A campaign's items, paged. @Filter: All, Pending, Found, Missing, Unregistered, Discrepancy (any, after counting),
  Unresolved (discrepancies not yet reconciled). @ItemId returns one item. @Search matches the start of the tag, serial or scanned code, or the name.
*/
CREATE OR ALTER PROCEDURE AssetAudit.usp_Item_List
    @Code           NVARCHAR(50),
    @Filter         VARCHAR(12) = 'All',
    @Search         NVARCHAR(100) = NULL,
    @PageNumber     INT = 1,
    @PageSize       INT = 50,
    @ItemId         BIGINT = NULL,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    SET @PageNumber = CASE WHEN @PageNumber < 1 THEN 1 ELSE @PageNumber END;
    SET @PageSize = CASE WHEN @PageSize < 1 THEN 50 WHEN @PageSize > 500 THEN 500 ELSE @PageSize END;
    DECLARE @Id INT = (SELECT CampaignId FROM AssetAudit.Campaign WHERE TenantId = @TenantId AND Code = @Code);
    IF @Id IS NULL THROW 51701, 'CAMPAIGN_NOT_FOUND|The audit campaign does not exist.', 1;

    SELECT i.ItemId
    INTO #I
    FROM AssetAudit.AuditItem i
    LEFT JOIN Asset.vw_AssetRef a ON a.AssetId = i.AssetId AND a.TenantId = @TenantId
    WHERE i.CampaignId = @Id AND i.TenantId = @TenantId
      AND (@ItemId IS NULL OR i.ItemId = @ItemId)
      AND (@Filter = 'All'
           OR (@Filter IN ('Pending', 'Found', 'Missing', 'Unregistered') AND i.Result = @Filter)
           OR (@Filter = 'Discrepancy' AND i.HasDiscrepancy = 1 AND i.Result <> 'Pending')
           OR (@Filter = 'Unresolved' AND i.HasDiscrepancy = 1 AND i.Result <> 'Pending' AND i.Resolution IS NULL))
      AND (@Search IS NULL OR a.AssetTag LIKE @Search + N'%' OR a.SerialNumber LIKE @Search + N'%' OR i.ScannedCode LIKE @Search + N'%' OR a.Name LIKE N'%' + @Search + N'%');

    SELECT i.ItemId, a.AssetTag, a.Name AS AssetName, a.SerialNumber, a.CategoryName, a.Status AS AssetStatus, i.InScope, i.Result, i.ScannedCode, i.Description,
           el.Code AS ExpectedLocationCode, el.Name AS ExpectedLocationName, ed.Name AS ExpectedDepartmentName, eu.DisplayName AS ExpectedUserName,
           fl.Code AS FoundLocationCode, fl.Name AS FoundLocationName, fu.UserName AS FoundUserName, fu.DisplayName AS FoundUserDisplayName,
           i.Condition, i.ScanCount, i.ChecklistJson, i.Notes, i.LocationMismatch, i.OwnerMismatch, i.IsDamaged, i.HasDiscrepancy,
           sb.DisplayName AS ScannedByName, i.ScannedAt, i.Resolution, i.ResolutionNotes, rb.DisplayName AS ResolvedByName, i.ResolvedAt
    FROM #I x
    INNER JOIN AssetAudit.AuditItem i ON i.ItemId = x.ItemId
    LEFT JOIN Asset.vw_AssetRef a ON a.AssetId = i.AssetId AND a.TenantId = @TenantId
    LEFT JOIN Core.Location el ON el.LocationId = i.ExpectedLocationId
    LEFT JOIN Core.Department ed ON ed.DepartmentId = i.ExpectedDepartmentId
    LEFT JOIN Security.UserAccount eu ON eu.UserId = i.ExpectedUserId
    LEFT JOIN Core.Location fl ON fl.LocationId = i.FoundLocationId
    LEFT JOIN Security.UserAccount fu ON fu.UserId = i.FoundUserId
    LEFT JOIN Security.UserAccount sb ON sb.UserId = i.ScannedBy
    LEFT JOIN Security.UserAccount rb ON rb.UserId = i.ResolvedBy
    ORDER BY CASE WHEN i.HasDiscrepancy = 1 AND i.Result <> 'Pending' AND i.Resolution IS NULL THEN 0 WHEN i.Result = 'Pending' THEN 1 ELSE 2 END,
             i.ScannedAt DESC, a.AssetTag, i.ItemId
    OFFSET (@PageNumber - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY;

    SELECT CAST(COUNT(*) AS BIGINT) FROM #I;
END;
GO
