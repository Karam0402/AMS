/* Allocations, returns, transfers, status changes and disposals between two dates. */
CREATE OR ALTER PROCEDURE Reporting.usp_Movements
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
    SET @FromDate = ISNULL(@FromDate, DATEADD(MONTH, -1, @ToDate));
    SELECT TOP (@MaxRows) m.EffectiveDate, a.AssetTag, a.Name, m.MovementType, m.FromStatus, m.ToStatus,
           fl.Name AS FromLocation, tl.Name AS ToLocation, fu.DisplayName AS FromUser, tu.DisplayName AS ToUser, m.Remarks, cb.DisplayName AS RecordedBy, m.CreatedAt AS RecordedAt
    FROM Asset.AssetMovement m
    INNER JOIN Asset.Asset a ON a.AssetId = m.AssetId
    LEFT JOIN Core.Location fl ON fl.LocationId = m.FromLocationId
    LEFT JOIN Core.Location tl ON tl.LocationId = m.ToLocationId
    LEFT JOIN Security.UserAccount fu ON fu.UserId = m.FromUserId
    LEFT JOIN Security.UserAccount tu ON tu.UserId = m.ToUserId
    LEFT JOIN Security.UserAccount cb ON cb.UserId = m.CreatedBy
    WHERE m.TenantId = @TenantId AND m.EffectiveDate BETWEEN @FromDate AND @ToDate
      AND (@LocationCode IS NULL OR a.LocationId IN (SELECT LocationId FROM Reporting.fn_LocationTree(@TenantId, @LocationCode)))
      AND (@DepartmentCode IS NULL OR a.DepartmentId IN (SELECT DepartmentId FROM Reporting.fn_DepartmentTree(@TenantId, @DepartmentCode)))
      AND (@CategoryCode IS NULL OR a.CategoryId IN (SELECT CategoryId FROM Reporting.fn_CategoryTree(@TenantId, @CategoryCode)))
    ORDER BY m.EffectiveDate DESC, m.MovementId DESC
    OPTION (RECOMPILE, MAXRECURSION 20);
END;
GO
