/* Vendors, paged, searched by code or name prefix. Result 1: page; result 2: total. */
CREATE OR ALTER PROCEDURE Asset.usp_Vendor_List
    @Search          NVARCHAR(100) = NULL,
    @IncludeInactive BIT = 0,
    @PageNumber      INT = 1,
    @PageSize        INT = 50,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @PageNumber < 1 OR @PageSize NOT BETWEEN 1 AND 500
        THROW 50202, 'INVALID_PAGE_SIZE|Page size must be between 1 and 500.', 1;

    DECLARE @Like NVARCHAR(210) = CASE WHEN @Search IS NULL THEN NULL
        ELSE REPLACE(REPLACE(REPLACE(@Search, N'[', N'[[]'), N'%', N'[%]'), N'_', N'[_]') + N'%' END;

    SELECT v.Code, v.Name, v.ContactName, v.Email, v.Phone, v.TaxNumber, v.Address, v.IsActive, v.RowVer,
           (SELECT COUNT_BIG(*) FROM Asset.Asset a WHERE a.TenantId = @TenantId AND a.VendorId = v.VendorId AND a.IsDeleted = 0) AS AssetCount
    FROM Asset.Vendor v
    WHERE v.TenantId = @TenantId AND (@IncludeInactive = 1 OR v.IsActive = 1)
      AND (@Like IS NULL OR v.Code LIKE @Like OR v.Name LIKE @Like)
    ORDER BY v.Name, v.Code
    OFFSET (@PageNumber - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY;

    SELECT COUNT_BIG(*) FROM Asset.Vendor v
    WHERE v.TenantId = @TenantId AND (@IncludeInactive = 1 OR v.IsActive = 1)
      AND (@Like IS NULL OR v.Code LIKE @Like OR v.Name LIKE @Like);
END;
GO
