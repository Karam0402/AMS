/* Discrepancies found by audits whose counting started between two dates (or one campaign), with how each was reconciled. */
CREATE OR ALTER PROCEDURE Reporting.usp_AuditDiscrepancies
    @FromDate        DATE = NULL,
    @ToDate          DATE = NULL,
    @CampaignCode    NVARCHAR(50) = NULL,
    @MaxRows         INT = NULL,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    SET @MaxRows = CASE WHEN @MaxRows IS NULL OR @MaxRows < 1 OR @MaxRows > 100000 THEN 100000 ELSE @MaxRows END;
    SET @ToDate = ISNULL(@ToDate, CAST(SYSUTCDATETIME() AS DATE));
    SET @FromDate = ISNULL(@FromDate, DATEADD(MONTH, -3, @ToDate));
    SELECT TOP (@MaxRows) c.Code AS Campaign, c.Status AS CampaignStatus, ISNULL(a.AssetTag, i.ScannedCode) AS AssetTag, ISNULL(a.Name, i.Description) AS Name,
           i.Result, CONCAT_WS(N', ',
               CASE WHEN i.Result = 'Missing' THEN N'Missing' END, CASE WHEN i.Result = 'Unregistered' THEN N'Unregistered' END,
               CASE WHEN i.InScope = 0 AND i.Result = 'Found' THEN N'Not expected' END, CASE WHEN i.LocationMismatch = 1 THEN N'Wrong location' END,
               CASE WHEN i.OwnerMismatch = 1 THEN N'Wrong owner' END, CASE WHEN i.IsDamaged = 1 THEN N'Damaged' END,
               CASE WHEN i.ScanCount > 1 THEN N'Duplicate tag' END) AS Issues,
           el.Name AS ExpectedLocation, fl.Name AS FoundLocation, eu.DisplayName AS ExpectedOwner, fu.DisplayName AS FoundOwner, i.Condition,
           sb.DisplayName AS ScannedBy, i.ScannedAt, i.Resolution, i.ResolutionNotes, rb.DisplayName AS ResolvedBy, i.ResolvedAt
    FROM AssetAudit.AuditItem i
    INNER JOIN AssetAudit.Campaign c ON c.CampaignId = i.CampaignId
    LEFT JOIN Asset.Asset a ON a.AssetId = i.AssetId
    LEFT JOIN Core.Location el ON el.LocationId = i.ExpectedLocationId
    LEFT JOIN Core.Location fl ON fl.LocationId = i.FoundLocationId
    LEFT JOIN Security.UserAccount eu ON eu.UserId = i.ExpectedUserId
    LEFT JOIN Security.UserAccount fu ON fu.UserId = i.FoundUserId
    LEFT JOIN Security.UserAccount sb ON sb.UserId = i.ScannedBy
    LEFT JOIN Security.UserAccount rb ON rb.UserId = i.ResolvedBy
    WHERE i.TenantId = @TenantId AND i.HasDiscrepancy = 1 AND i.Result <> 'Pending'
      AND (@CampaignCode IS NOT NULL OR CAST(c.StartedAt AS DATE) BETWEEN @FromDate AND @ToDate)
      AND (@CampaignCode IS NULL OR c.Code = @CampaignCode)
    ORDER BY c.StartedAt DESC, i.ItemId
    OPTION (RECOMPILE);
END;
GO
