/* The campaigns one asset was part of, newest first, with what the audit found. */
CREATE OR ALTER PROCEDURE AssetAudit.usp_Asset_History
    @AssetTag       NVARCHAR(60),
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    SELECT TOP (50) c.Code, c.Name, c.Status, i.Result, i.InScope, i.Condition, fl.Name AS FoundLocationName, i.LocationMismatch, i.OwnerMismatch,
           i.IsDamaged, i.HasDiscrepancy, i.Resolution, i.ScannedAt, sb.DisplayName AS ScannedByName
    FROM AssetAudit.AuditItem i
    INNER JOIN AssetAudit.Campaign c ON c.CampaignId = i.CampaignId
    INNER JOIN Asset.vw_AssetRef a ON a.AssetId = i.AssetId AND a.TenantId = @TenantId
    LEFT JOIN Core.Location fl ON fl.LocationId = i.FoundLocationId
    LEFT JOIN Security.UserAccount sb ON sb.UserId = i.ScannedBy
    WHERE i.TenantId = @TenantId AND a.AssetTag = @AssetTag
    ORDER BY ISNULL(c.StartedAt, c.CreatedAt) DESC;
END;
GO
