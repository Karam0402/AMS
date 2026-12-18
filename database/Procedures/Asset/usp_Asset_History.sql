/* An asset's movements (registration, allocation, transfer, return, status changes, disposal), newest first. */
CREATE OR ALTER PROCEDURE Asset.usp_Asset_History
    @AssetTag       NVARCHAR(60),
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @Id BIGINT = (SELECT AssetId FROM Asset.Asset WHERE TenantId = @TenantId AND AssetTag = @AssetTag AND IsDeleted = 0);
    IF @Id IS NULL THROW 51401, 'ASSET_NOT_FOUND|The asset does not exist.', 1;

    SELECT TOP (500) m.MovementId, m.MovementType, m.EffectiveDate, m.FromStatus, m.ToStatus,
           fl.Name AS FromLocationName, tl.Name AS ToLocationName, fd.Name AS FromDepartmentName, td.Name AS ToDepartmentName,
           fu.DisplayName AS FromUserName, tu.DisplayName AS ToUserName, m.Remarks, cb.DisplayName AS CreatedByName, m.CreatedAt,
           st.Name AS StatusName, v.Name AS VendorName,
           (SELECT STRING_AGG(cu.DisplayName, N', ') FROM OPENJSON(m.CcUsers) j JOIN Security.UserAccount cu ON cu.TenantId = m.TenantId AND cu.UserName = CAST(j.value AS NVARCHAR(100))) AS CcNames
    FROM Asset.AssetMovement m
    LEFT JOIN Core.Location fl ON fl.LocationId = m.FromLocationId
    LEFT JOIN Core.Location tl ON tl.LocationId = m.ToLocationId
    LEFT JOIN Core.Department fd ON fd.DepartmentId = m.FromDepartmentId
    LEFT JOIN Core.Department td ON td.DepartmentId = m.ToDepartmentId
    LEFT JOIN Security.UserAccount fu ON fu.UserId = m.FromUserId
    LEFT JOIN Security.UserAccount tu ON tu.UserId = m.ToUserId
    LEFT JOIN Security.UserAccount cb ON cb.UserId = m.CreatedBy
    LEFT JOIN Core.Status st ON st.StatusId = m.StatusId
    LEFT JOIN Core.Vendor v ON v.VendorId = m.VendorId
    WHERE m.TenantId = @TenantId AND m.AssetId = @Id
    ORDER BY m.MovementId DESC;
END;
GO
