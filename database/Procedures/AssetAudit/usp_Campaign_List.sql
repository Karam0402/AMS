/* Campaigns, paged, with progress counts. @OnlyMine: campaigns the caller is an auditor of. @Status 'Open' means not Closed or Cancelled. */
CREATE OR ALTER PROCEDURE AssetAudit.usp_Campaign_List
    @Search         NVARCHAR(100) = NULL,
    @Status         VARCHAR(16) = NULL,
    @OnlyMine       BIT = 0,
    @PageNumber     INT = 1,
    @PageSize       INT = 25,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    SET @PageNumber = CASE WHEN @PageNumber < 1 THEN 1 ELSE @PageNumber END;
    SET @PageSize = CASE WHEN @PageSize < 1 THEN 25 WHEN @PageSize > 200 THEN 200 ELSE @PageSize END;

    SELECT c.CampaignId, c.Code, c.Name, c.ScopeType, c.ScopeCode, c.PlannedStart, c.PlannedEnd, c.Status, c.CreatedAt
    INTO #C
    FROM AssetAudit.Campaign c
    WHERE c.TenantId = @TenantId
      AND (@Search IS NULL OR c.Code LIKE @Search + N'%' OR c.Name LIKE N'%' + @Search + N'%')
      AND (@Status IS NULL OR (@Status = 'Open' AND c.Status NOT IN ('Closed', 'Cancelled')) OR c.Status = @Status)
      AND (@OnlyMine = 0 OR EXISTS (SELECT 1 FROM AssetAudit.CampaignAuditor x WHERE x.CampaignId = c.CampaignId AND x.UserId = @UserId));

    SELECT c.Code, c.Name, c.ScopeType, c.ScopeCode, c.PlannedStart, c.PlannedEnd, c.Status,
           ISNULL(s.Total, 0) AS TotalItems, ISNULL(s.Counted, 0) AS CountedItems, ISNULL(s.Discrepancies, 0) AS Discrepancies,
           (SELECT COUNT(*) FROM AssetAudit.CampaignAuditor x WHERE x.CampaignId = c.CampaignId) AS AuditorCount,
           CAST(CASE WHEN EXISTS (SELECT 1 FROM AssetAudit.CampaignAuditor x WHERE x.CampaignId = c.CampaignId AND x.UserId = @UserId) THEN 1 ELSE 0 END AS BIT) AS IsAuditor,
           CAST(CASE WHEN c.Status IN ('Planned', 'InProgress') AND c.PlannedEnd < CAST(SYSUTCDATETIME() AS DATE) THEN 1 ELSE 0 END AS BIT) AS IsOverdue
    FROM #C c
    OUTER APPLY (
        SELECT SUM(CASE WHEN i.InScope = 1 THEN 1 ELSE 0 END) AS Total,
               SUM(CASE WHEN i.InScope = 1 AND i.Result <> 'Pending' THEN 1 ELSE 0 END) AS Counted,
               SUM(CASE WHEN i.HasDiscrepancy = 1 AND i.Result <> 'Pending' THEN 1 ELSE 0 END) AS Discrepancies
        FROM AssetAudit.AuditItem i WHERE i.CampaignId = c.CampaignId
    ) s
    ORDER BY CASE c.Status WHEN 'InProgress' THEN 0 WHEN 'Planned' THEN 1 WHEN 'Closed' THEN 3 WHEN 'Cancelled' THEN 4 ELSE 2 END, c.PlannedStart DESC, c.Code
    OFFSET (@PageNumber - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY;

    SELECT CAST(COUNT(*) AS BIGINT) FROM #C;
END;
GO
