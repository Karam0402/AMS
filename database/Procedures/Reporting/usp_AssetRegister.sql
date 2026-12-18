/* Asset register: every asset with its classification, place, owner, purchase and warranty. */
CREATE OR ALTER PROCEDURE Reporting.usp_AssetRegister
    @Status          VARCHAR(20) = NULL,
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
    SELECT TOP (@MaxRows) a.AssetTag, a.Name, c.Name AS Category, t.Name AS AssetType, a.Classification, a.SerialNumber, a.Manufacturer, a.Model,
           a.Status, COALESCE(cn.Name, a.Condition) AS Condition, l.Name AS Location, d.Name AS Department, u.DisplayName AS AssignedTo, v.Name AS Vendor,
           a.PurchaseDate, a.PurchaseCost, a.CurrencyCode AS Currency, a.InvoiceNumber, a.WarrantyExpiry, a.CreatedAt AS RegisteredAt
    FROM Asset.Asset a
    INNER JOIN Core.Category c ON c.CategoryId = a.CategoryId
    LEFT JOIN Asset.AssetType t ON t.AssetTypeId = a.AssetTypeId
    LEFT JOIN Core.Location l ON l.LocationId = a.LocationId
    LEFT JOIN Core.Department d ON d.DepartmentId = a.DepartmentId
    LEFT JOIN Security.UserAccount u ON u.UserId = a.AssignedUserId
    LEFT JOIN Core.Vendor v ON v.VendorId = a.VendorId
    LEFT JOIN Core.Condition cn ON cn.TenantId = a.TenantId AND cn.Code = a.Condition
    WHERE a.TenantId = @TenantId AND a.IsDeleted = 0
      AND (@Status IS NULL OR a.Status = @Status)
      AND (@LocationCode IS NULL OR a.LocationId IN (SELECT LocationId FROM Reporting.fn_LocationTree(@TenantId, @LocationCode)))
      AND (@DepartmentCode IS NULL OR a.DepartmentId IN (SELECT DepartmentId FROM Reporting.fn_DepartmentTree(@TenantId, @DepartmentCode)))
      AND (@CategoryCode IS NULL OR a.CategoryId IN (SELECT CategoryId FROM Reporting.fn_CategoryTree(@TenantId, @CategoryCode)))
    ORDER BY a.AssetTag
    OPTION (RECOMPILE, MAXRECURSION 20);
END;
GO
