/* One campaign with its counts, then its auditors. */
CREATE OR ALTER PROCEDURE AssetAudit.usp_Campaign_Get
    @Code           NVARCHAR(50),
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    DECLARE @Id INT = (SELECT CampaignId FROM AssetAudit.Campaign WHERE TenantId = @TenantId AND Code = @Code);

    SELECT c.Code, c.Name, c.ScopeType, c.ScopeCode,
           COALESCE(l.Name, d.Name, cat.Name, u.DisplayName) AS ScopeName, c.ScopeTagsJson,
           c.PlannedStart, c.PlannedEnd, c.Instructions, c.ChecklistJson, c.Status, c.StartedAt, c.SubmittedAt, c.ApprovedAt,
           ab.DisplayName AS ApprovedByName, c.ClosedAt, c.LastRemarks, cb.DisplayName AS CreatedByName, c.CreatedAt, c.RowVer,
           CAST(CASE WHEN EXISTS (SELECT 1 FROM AssetAudit.CampaignAuditor x WHERE x.CampaignId = c.CampaignId AND x.UserId = @UserId) THEN 1 ELSE 0 END AS BIT) AS IsAuditor,
           ISNULL(s.Total, 0) AS TotalItems, ISNULL(s.Pending, 0) AS PendingItems, ISNULL(s.Found, 0) AS FoundItems, ISNULL(s.Missing, 0) AS MissingItems,
           ISNULL(s.Unregistered, 0) AS UnregisteredItems, ISNULL(s.OutOfScope, 0) AS OutOfScopeItems, ISNULL(s.LocationMismatch, 0) AS LocationMismatches,
           ISNULL(s.OwnerMismatch, 0) AS OwnerMismatches, ISNULL(s.Damaged, 0) AS DamagedItems, ISNULL(s.Duplicates, 0) AS DuplicateItems,
           ISNULL(s.Discrepancies, 0) AS Discrepancies, ISNULL(s.Unresolved, 0) AS UnresolvedDiscrepancies
    FROM AssetAudit.Campaign c
    LEFT JOIN Core.Location l ON c.ScopeType = 'Location' AND l.TenantId = c.TenantId AND l.Code = c.ScopeCode AND l.IsDeleted = 0
    LEFT JOIN Core.Department d ON c.ScopeType = 'Department' AND d.TenantId = c.TenantId AND d.Code = c.ScopeCode AND d.IsDeleted = 0
    LEFT JOIN Asset.Category cat ON c.ScopeType = 'Category' AND cat.TenantId = c.TenantId AND cat.Code = c.ScopeCode
    LEFT JOIN Security.UserAccount u ON c.ScopeType = 'Employee' AND u.TenantId = c.TenantId AND u.NormalizedUserName = UPPER(c.ScopeCode)
    LEFT JOIN Security.UserAccount ab ON ab.UserId = c.ApprovedBy
    LEFT JOIN Security.UserAccount cb ON cb.UserId = c.CreatedBy
    OUTER APPLY (
        SELECT SUM(CASE WHEN i.InScope = 1 THEN 1 ELSE 0 END) AS Total,
               SUM(CASE WHEN i.Result = 'Pending' THEN 1 ELSE 0 END) AS Pending,
               SUM(CASE WHEN i.Result = 'Found' AND i.InScope = 1 THEN 1 ELSE 0 END) AS Found,
               SUM(CASE WHEN i.Result = 'Missing' THEN 1 ELSE 0 END) AS Missing,
               SUM(CASE WHEN i.Result = 'Unregistered' THEN 1 ELSE 0 END) AS Unregistered,
               SUM(CASE WHEN i.InScope = 0 AND i.AssetId IS NOT NULL AND i.Result <> 'Unregistered' THEN 1 ELSE 0 END) AS OutOfScope,
               SUM(CASE WHEN i.LocationMismatch = 1 THEN 1 ELSE 0 END) AS LocationMismatch,
               SUM(CASE WHEN i.OwnerMismatch = 1 THEN 1 ELSE 0 END) AS OwnerMismatch,
               SUM(CASE WHEN i.IsDamaged = 1 THEN 1 ELSE 0 END) AS Damaged,
               SUM(CASE WHEN i.ScanCount > 1 THEN 1 ELSE 0 END) AS Duplicates,
               SUM(CASE WHEN i.HasDiscrepancy = 1 AND i.Result <> 'Pending' THEN 1 ELSE 0 END) AS Discrepancies,
               SUM(CASE WHEN i.HasDiscrepancy = 1 AND i.Result <> 'Pending' AND i.Resolution IS NULL THEN 1 ELSE 0 END) AS Unresolved
        FROM AssetAudit.AuditItem i WHERE i.CampaignId = c.CampaignId
    ) s
    WHERE c.CampaignId = @Id;

    SELECT u.UserName, u.DisplayName,
           (SELECT COUNT(*) FROM AssetAudit.AuditItem i WHERE i.CampaignId = @Id AND i.ScannedBy = u.UserId) AS ScannedItems
    FROM AssetAudit.CampaignAuditor a
    INNER JOIN Security.UserAccount u ON u.UserId = a.UserId
    WHERE a.CampaignId = @Id
    ORDER BY u.DisplayName;
END;
GO
