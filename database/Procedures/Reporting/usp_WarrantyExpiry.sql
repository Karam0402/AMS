/* Assets whose warranty ends within @Days days (default 90), and those that ended in the last 30 days. */
CREATE OR ALTER PROCEDURE Reporting.usp_WarrantyExpiry
    @Days            INT = 90,
    @LocationCode    NVARCHAR(50) = NULL,
    @DepartmentCode  NVARCHAR(50) = NULL,
    @CategoryCode    NVARCHAR(50) = NULL,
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
    DECLARE @Today DATE = CAST(SYSUTCDATETIME() AS DATE);
    SET @Days = CASE WHEN @Days IS NULL OR @Days < 1 THEN 90 WHEN @Days > 1095 THEN 1095 ELSE @Days END;
    SELECT TOP (@MaxRows) a.AssetTag, a.Name, c.Name AS Category, a.SerialNumber, v.Name AS Vendor, a.WarrantyStart, a.WarrantyExpiry,
           DATEDIFF(DAY, @Today, a.WarrantyExpiry) AS DaysLeft, a.Status, l.Name AS Location, u.DisplayName AS AssignedTo
    FROM Asset.Asset a
    INNER JOIN Asset.Category c ON c.CategoryId = a.CategoryId
    LEFT JOIN Asset.Vendor v ON v.VendorId = a.VendorId
    LEFT JOIN Core.Location l ON l.LocationId = a.LocationId
    LEFT JOIN Security.UserAccount u ON u.UserId = a.AssignedUserId
    WHERE a.TenantId = @TenantId AND a.IsDeleted = 0 AND a.Status <> 'Disposed'
      AND a.WarrantyExpiry BETWEEN DATEADD(DAY, -30, @Today) AND DATEADD(DAY, @Days, @Today)
      AND (@LocationCode IS NULL OR a.LocationId IN (SELECT LocationId FROM Reporting.fn_LocationTree(@TenantId, @LocationCode)))
      AND (@DepartmentCode IS NULL OR a.DepartmentId IN (SELECT DepartmentId FROM Reporting.fn_DepartmentTree(@TenantId, @DepartmentCode)))
      AND (@CategoryCode IS NULL OR a.CategoryId IN (SELECT CategoryId FROM Reporting.fn_CategoryTree(@TenantId, @CategoryCode)))
    ORDER BY a.WarrantyExpiry, a.AssetTag
    OPTION (RECOMPILE, MAXRECURSION 20);
END;
GO
