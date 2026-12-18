/* Vendors (Core.Vendor), paged, searched by code, name or registration no. 1 (prefix). Result 1: page; result 2: total. */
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

    SELECT v.Code, v.Name, v.ContactName, v.Email, v.Phone, v.TaxNumber, v.RegistrationNo2, v.RegistrationNo3,
           v.AddressLine1, v.AddressLine2, v.City, v.State, v.PostalCode, v.Country, v.Rating, v.IsCustomer,
           v.ShowInTicketReportedBy, v.CreateUser, v.Amount, l.Code AS LocationCode, l.Name AS LocationName, v.Notes,
           v.IsActive, v.RowVer,
           (SELECT COUNT_BIG(*) FROM Asset.Asset a WHERE a.TenantId = @TenantId AND a.VendorId = v.VendorId AND a.IsDeleted = 0) AS AssetCount,
           COALESCE(mu.DisplayName, cu.DisplayName) AS ChangedBy, COALESCE(v.ModifiedAt, v.CreatedAt) AS ChangedAt
    FROM Core.Vendor v
    LEFT JOIN Core.Location l ON l.LocationId = v.LocationId
    LEFT JOIN Security.UserAccount mu ON mu.UserId = v.ModifiedBy
    LEFT JOIN Security.UserAccount cu ON cu.UserId = v.CreatedBy
    WHERE v.TenantId = @TenantId AND (@IncludeInactive = 1 OR v.IsActive = 1)
      AND (@Like IS NULL OR v.Code LIKE @Like OR v.Name LIKE @Like OR v.TaxNumber LIKE @Like)
    ORDER BY v.Name, v.Code
    OFFSET (@PageNumber - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY;

    SELECT COUNT_BIG(*) FROM Core.Vendor v
    WHERE v.TenantId = @TenantId AND (@IncludeInactive = 1 OR v.IsActive = 1)
      AND (@Like IS NULL OR v.Code LIKE @Like OR v.Name LIKE @Like OR v.TaxNumber LIKE @Like);
END;
GO
