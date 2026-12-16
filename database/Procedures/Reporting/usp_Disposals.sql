/* Assets disposed of between two dates, with method, value and book cost. */
CREATE OR ALTER PROCEDURE Reporting.usp_Disposals
    @FromDate        DATE = NULL,
    @ToDate          DATE = NULL,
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
    SET @ToDate = ISNULL(@ToDate, CAST(SYSUTCDATETIME() AS DATE));
    SET @FromDate = ISNULL(@FromDate, DATEADD(YEAR, -1, @ToDate));
    SELECT TOP (@MaxRows) a.DisposedAt, a.AssetTag, a.Name, c.Name AS Category, a.SerialNumber, a.DisposalMethod, a.DisposalValue,
           a.PurchaseDate, a.PurchaseCost, ISNULL(a.DisposalValue, 0) - ISNULL(a.PurchaseCost, 0) AS GainOrLoss, l.Name AS LastLocation
    FROM Asset.Asset a
    INNER JOIN Asset.Category c ON c.CategoryId = a.CategoryId
    LEFT JOIN Core.Location l ON l.LocationId = a.LocationId
    WHERE a.TenantId = @TenantId AND a.IsDeleted = 0 AND a.Status = 'Disposed' AND a.DisposedAt BETWEEN @FromDate AND @ToDate
      AND (@LocationCode IS NULL OR a.LocationId IN (SELECT LocationId FROM Reporting.fn_LocationTree(@TenantId, @LocationCode)))
      AND (@DepartmentCode IS NULL OR a.DepartmentId IN (SELECT DepartmentId FROM Reporting.fn_DepartmentTree(@TenantId, @DepartmentCode)))
      AND (@CategoryCode IS NULL OR a.CategoryId IN (SELECT CategoryId FROM Reporting.fn_CategoryTree(@TenantId, @CategoryCode)))
    ORDER BY a.DisposedAt DESC, a.AssetTag
    OPTION (RECOMPILE, MAXRECURSION 20);
END;
GO
