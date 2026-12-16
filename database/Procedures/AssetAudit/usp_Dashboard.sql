/*
  Audit dashboard: campaign counts, the last 12 months' verification accuracy and discrepancies by kind, campaigns in
  progress with their progress, and how many assets have not been verified in the last 12 months.
*/
CREATE OR ALTER PROCEDURE AssetAudit.usp_Dashboard
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    DECLARE @Since DATETIME2(3) = DATEADD(MONTH, -12, SYSUTCDATETIME());

    SELECT i.*
    INTO #Recent
    FROM AssetAudit.AuditItem i
    INNER JOIN AssetAudit.Campaign c ON c.CampaignId = i.CampaignId
    WHERE c.TenantId = @TenantId AND c.Status IN ('Approved', 'Closed') AND c.ApprovedAt >= @Since;

    SELECT
        (SELECT COUNT(*) FROM AssetAudit.Campaign WHERE TenantId = @TenantId AND Status = 'Planned') AS PlannedCount,
        (SELECT COUNT(*) FROM AssetAudit.Campaign WHERE TenantId = @TenantId AND Status = 'InProgress') AS InProgressCount,
        (SELECT COUNT(*) FROM AssetAudit.Campaign WHERE TenantId = @TenantId AND Status IN ('Verified', 'DiscrepancyFound', 'UnderReview')) AS AwaitingReviewCount,
        (SELECT COUNT(*) FROM AssetAudit.Campaign WHERE TenantId = @TenantId AND Status IN ('Approved', 'Closed') AND ApprovedAt >= @Since) AS CompletedLast12Months,
        (SELECT COUNT(*) FROM AssetAudit.Campaign WHERE TenantId = @TenantId AND Status IN ('Planned', 'InProgress') AND PlannedEnd < CAST(SYSUTCDATETIME() AS DATE)) AS OverdueCount,
        (SELECT COUNT(*) FROM #Recent WHERE InScope = 1) AS AssetsAudited,
        (SELECT CAST(ROUND(100.0 * SUM(CASE WHEN Result = 'Found' AND HasDiscrepancy = 0 THEN 1 ELSE 0 END) / NULLIF(COUNT(*), 0), 1) AS DECIMAL(5,1)) FROM #Recent WHERE InScope = 1) AS AccuracyPercent,
        (SELECT COUNT(*) FROM Asset.vw_AssetRef a WHERE a.TenantId = @TenantId AND a.Status <> 'Disposed'
            AND NOT EXISTS (SELECT 1 FROM #Recent r WHERE r.AssetId = a.AssetId AND r.Result = 'Found')) AS NotVerifiedIn12Months,
        (SELECT COUNT(*) FROM Asset.vw_AssetRef a WHERE a.TenantId = @TenantId AND a.Status <> 'Disposed') AS ActiveAssets;

    SELECT Kind, Items FROM (
        SELECT 'Missing' AS Kind, SUM(CASE WHEN Result = 'Missing' THEN 1 ELSE 0 END) AS Items, 1 AS Ord FROM #Recent
        UNION ALL SELECT 'Unregistered', SUM(CASE WHEN Result = 'Unregistered' THEN 1 ELSE 0 END), 2 FROM #Recent
        UNION ALL SELECT 'WrongLocation', SUM(CASE WHEN LocationMismatch = 1 THEN 1 ELSE 0 END), 3 FROM #Recent
        UNION ALL SELECT 'WrongOwner', SUM(CASE WHEN OwnerMismatch = 1 THEN 1 ELSE 0 END), 4 FROM #Recent
        UNION ALL SELECT 'Damaged', SUM(CASE WHEN IsDamaged = 1 THEN 1 ELSE 0 END), 5 FROM #Recent
        UNION ALL SELECT 'Duplicate', SUM(CASE WHEN ScanCount > 1 THEN 1 ELSE 0 END), 6 FROM #Recent
        UNION ALL SELECT 'OutOfScope', SUM(CASE WHEN InScope = 0 AND Result = 'Found' THEN 1 ELSE 0 END), 7 FROM #Recent
    ) k ORDER BY Ord;

    SELECT TOP (10) c.Code, c.Name, c.Status, c.PlannedEnd,
           SUM(CASE WHEN i.InScope = 1 THEN 1 ELSE 0 END) AS TotalItems,
           SUM(CASE WHEN i.InScope = 1 AND i.Result <> 'Pending' THEN 1 ELSE 0 END) AS CountedItems,
           SUM(CASE WHEN i.HasDiscrepancy = 1 AND i.Result <> 'Pending' THEN 1 ELSE 0 END) AS Discrepancies
    FROM AssetAudit.Campaign c
    LEFT JOIN AssetAudit.AuditItem i ON i.CampaignId = c.CampaignId
    WHERE c.TenantId = @TenantId AND c.Status IN ('InProgress', 'Verified', 'DiscrepancyFound', 'UnderReview')
    GROUP BY c.Code, c.Name, c.Status, c.PlannedEnd
    ORDER BY c.PlannedEnd;
END;
GO
