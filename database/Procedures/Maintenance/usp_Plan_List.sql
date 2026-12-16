/* Preventive maintenance plans, paged, with the asset and technician. Filters: search (code or name), asset, active. */
CREATE OR ALTER PROCEDURE Maintenance.usp_Plan_List
    @Search          NVARCHAR(100) = NULL,
    @AssetTag        NVARCHAR(60) = NULL,
    @IncludeInactive BIT = 0,
    @PageNumber      INT = 1,
    @PageSize        INT = 25,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @PageNumber < 1 SET @PageNumber = 1;
    IF @PageSize NOT BETWEEN 1 AND 200 SET @PageSize = 25;
    DECLARE @Like NVARCHAR(210) = CASE WHEN @Search IS NULL THEN NULL
        ELSE REPLACE(REPLACE(REPLACE(@Search, N'[', N'[[]'), N'%', N'[%]'), N'_', N'[_]') + N'%' END;

    SELECT p.Code, p.Name, a.AssetTag, a.Name AS AssetName, p.Frequency, p.IntervalCount, p.NextDueDate, p.LeadDays, p.Priority,
           u.UserName AS AssignedUserName, u.DisplayName AS AssignedUserDisplayName, p.IsActive,
           (SELECT COUNT_BIG(*) FROM Maintenance.WorkOrder w WHERE w.TenantId = @TenantId AND w.PlanId = p.PlanId AND w.Status IN ('Open', 'InProgress', 'OnHold')) AS OpenWorkOrders
    FROM Maintenance.[Plan] p
    INNER JOIN Asset.vw_AssetRef a ON a.AssetId = p.AssetId AND a.TenantId = @TenantId
    LEFT JOIN Security.UserAccount u ON u.UserId = p.AssignedUserId
    WHERE p.TenantId = @TenantId
      AND (@IncludeInactive = 1 OR p.IsActive = 1)
      AND (@AssetTag IS NULL OR a.AssetTag = @AssetTag)
      AND (@Like IS NULL OR p.Code LIKE @Like OR p.Name LIKE N'%' + @Like OR a.AssetTag LIKE @Like)
    ORDER BY p.IsActive DESC, p.NextDueDate, p.Code
    OFFSET (@PageNumber - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY;

    SELECT COUNT_BIG(*)
    FROM Maintenance.[Plan] p
    INNER JOIN Asset.vw_AssetRef a ON a.AssetId = p.AssetId AND a.TenantId = @TenantId
    WHERE p.TenantId = @TenantId
      AND (@IncludeInactive = 1 OR p.IsActive = 1)
      AND (@AssetTag IS NULL OR a.AssetTag = @AssetTag)
      AND (@Like IS NULL OR p.Code LIKE @Like OR p.Name LIKE N'%' + @Like OR a.AssetTag LIKE @Like);
END;
GO
