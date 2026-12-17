/*
  Asset search with filters, paged. Search matches the start of the tag, name or serial number. Category, location
  and department filters include everything below the chosen node. WarrantyWithinDays lists assets whose warranty
  ends between today and that many days ahead. Result 1: page; result 2: total.
*/
CREATE OR ALTER PROCEDURE Asset.usp_Asset_Search
    @Search              NVARCHAR(100) = NULL,
    @CategoryCode        NVARCHAR(50) = NULL,
    @TypeCode            NVARCHAR(50) = NULL,
    @Status              VARCHAR(20) = NULL,
    @StatusCode          NVARCHAR(50) = NULL,
    @LocationCode        NVARCHAR(50) = NULL,
    @DepartmentCode      NVARCHAR(50) = NULL,
    @AssignedUserName    NVARCHAR(100) = NULL,
    @VendorCode          NVARCHAR(50) = NULL,
    @WarrantyWithinDays  INT = NULL,
    @SortBy              VARCHAR(20) = 'Recent',
    @PageNumber          INT = 1,
    @PageSize            INT = 25,
    @TenantId            INT,
    @UserId              BIGINT,
    @CorrelationId       VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @PageNumber < 1 OR @PageSize NOT BETWEEN 1 AND 500
        THROW 50202, 'INVALID_PAGE_SIZE|Page size must be between 1 and 500.', 1;

    DECLARE @Like NVARCHAR(210) = CASE WHEN @Search IS NULL THEN NULL
        ELSE REPLACE(REPLACE(REPLACE(@Search, N'[', N'[[]'), N'%', N'[%]'), N'_', N'[_]') + N'%' END;

    CREATE TABLE #Cat (CategoryId INT PRIMARY KEY);
    CREATE TABLE #Loc (LocationId INT PRIMARY KEY);
    CREATE TABLE #Dep (DepartmentId INT PRIMARY KEY);
    DECLARE @UseCat BIT = 0, @UseLoc BIT = 0, @UseDep BIT = 0, @TypeId INT = NULL, @AssignedId BIGINT = NULL, @VendorId INT = NULL;

    IF @CategoryCode IS NOT NULL
    BEGIN
        SET @UseCat = 1;
        WITH t AS (SELECT CategoryId FROM Core.Category WHERE TenantId = @TenantId AND Code = @CategoryCode
                   UNION ALL SELECT c.CategoryId FROM Core.Category c INNER JOIN t ON c.ParentCategoryId = t.CategoryId WHERE c.TenantId = @TenantId)
        INSERT INTO #Cat SELECT CategoryId FROM t;
    END;
    IF @LocationCode IS NOT NULL
    BEGIN
        SET @UseLoc = 1;
        WITH t AS (SELECT LocationId FROM Core.Location WHERE TenantId = @TenantId AND Code = @LocationCode AND IsDeleted = 0
                   UNION ALL SELECT l.LocationId FROM Core.Location l INNER JOIN t ON l.ParentLocationId = t.LocationId WHERE l.TenantId = @TenantId AND l.IsDeleted = 0)
        INSERT INTO #Loc SELECT LocationId FROM t OPTION (MAXRECURSION 20);
    END;
    IF @DepartmentCode IS NOT NULL
    BEGIN
        SET @UseDep = 1;
        WITH t AS (SELECT DepartmentId FROM Core.Department WHERE TenantId = @TenantId AND Code = @DepartmentCode AND IsDeleted = 0
                   UNION ALL SELECT d.DepartmentId FROM Core.Department d INNER JOIN t ON d.ParentDepartmentId = t.DepartmentId WHERE d.TenantId = @TenantId AND d.IsDeleted = 0)
        INSERT INTO #Dep SELECT DepartmentId FROM t OPTION (MAXRECURSION 20);
    END;
    DECLARE @StatusId INT = NULL;
    IF @StatusCode IS NOT NULL SET @StatusId = ISNULL((SELECT StatusId FROM Core.Status WHERE TenantId = @TenantId AND Code = @StatusCode), -1);
    IF @TypeCode IS NOT NULL SET @TypeId = ISNULL((SELECT AssetTypeId FROM Asset.AssetType WHERE TenantId = @TenantId AND Code = @TypeCode), -1);
    IF @AssignedUserName IS NOT NULL SET @AssignedId = ISNULL((SELECT UserId FROM Security.UserAccount WHERE TenantId = @TenantId AND NormalizedUserName = UPPER(@AssignedUserName)), -1);
    IF @VendorCode IS NOT NULL SET @VendorId = ISNULL((SELECT VendorId FROM Core.Vendor WHERE TenantId = @TenantId AND Code = @VendorCode), -1);
    DECLARE @Today DATE = CAST(SYSUTCDATETIME() AS DATE);

    SELECT a.AssetId INTO #Hit
    FROM Asset.Asset a
    WHERE a.TenantId = @TenantId AND a.IsDeleted = 0
      AND (@Like IS NULL OR a.AssetTag LIKE @Like OR a.Name LIKE @Like OR a.SerialNumber LIKE @Like)
      AND (@UseCat = 0 OR a.CategoryId IN (SELECT CategoryId FROM #Cat))
      AND (@UseLoc = 0 OR a.LocationId IN (SELECT LocationId FROM #Loc))
      AND (@UseDep = 0 OR a.DepartmentId IN (SELECT DepartmentId FROM #Dep))
      AND (@TypeId IS NULL OR a.AssetTypeId = @TypeId)
      AND (@Status IS NULL OR a.Status = @Status)
      AND (@StatusId IS NULL OR a.StatusId = @StatusId)
      AND (@AssignedId IS NULL OR a.AssignedUserId = @AssignedId)
      AND (@VendorId IS NULL OR a.VendorId = @VendorId)
      AND (@WarrantyWithinDays IS NULL OR (a.WarrantyExpiry >= @Today AND a.WarrantyExpiry <= DATEADD(DAY, @WarrantyWithinDays, @Today)))
    OPTION (RECOMPILE);

    SELECT a.AssetTag, a.Name, c.Name AS CategoryName, t.Name AS TypeName, a.SerialNumber, a.Status, s.Code AS StatusCode, s.Name AS StatusName,
           st.Code AS StatusTypeCode, a.Condition, l.Code AS LocationCode, l.Name AS LocationName, d.Name AS DepartmentName,
           u.DisplayName AS AssignedUserDisplayName, b.Name AS BrandName, m.Name AS ModelName, v.Name AS VendorName,
           a.WarrantyExpiry, a.PurchaseCost, a.CurrencyCode, a.CreatedAt
    FROM #Hit h
    INNER JOIN Asset.Asset a ON a.AssetId = h.AssetId
    INNER JOIN Core.Category c ON c.CategoryId = a.CategoryId
    LEFT JOIN Asset.AssetType t ON t.AssetTypeId = a.AssetTypeId
    LEFT JOIN Core.Status s ON s.StatusId = a.StatusId
    LEFT JOIN Core.StatusType st ON st.StatusTypeId = s.StatusTypeId
    LEFT JOIN Core.Brand b ON b.BrandId = a.BrandId
    LEFT JOIN Core.Model m ON m.ModelId = a.ModelId
    LEFT JOIN Core.Vendor v ON v.VendorId = a.VendorId
    LEFT JOIN Core.Location l ON l.LocationId = a.LocationId
    LEFT JOIN Core.Department d ON d.DepartmentId = a.DepartmentId
    LEFT JOIN Security.UserAccount u ON u.UserId = a.AssignedUserId
    ORDER BY CASE WHEN @SortBy = 'Name' THEN a.Name END,
             CASE WHEN @SortBy = 'Tag' THEN a.AssetTag END,
             CASE WHEN @SortBy = 'Warranty' THEN a.WarrantyExpiry END,
             a.AssetId DESC
    OFFSET (@PageNumber - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY;

    SELECT COUNT_BIG(*) FROM #Hit;
END;
GO
