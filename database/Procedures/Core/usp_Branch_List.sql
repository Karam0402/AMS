/* Branches (Core.Branch), with their company, location and last change, name order. */
CREATE OR ALTER PROCEDURE Core.usp_Branch_List
    @IncludeInactive BIT = 0,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT b.Code, b.Name, o.Code AS OrganizationCode, o.Name AS OrganizationName, l.Code AS LocationCode, l.Name AS LocationName,
           b.ContactName, b.Email, b.Phone, b.AddressLine1, b.AddressLine2, b.City, b.State, b.PostalCode, b.Country, b.IsActive,
           COALESCE(mu.DisplayName, cu.DisplayName) AS ChangedBy, COALESCE(b.ModifiedAt, b.CreatedAt) AS ChangedAt, b.RowVer
    FROM Core.Branch b
    LEFT JOIN Core.Organization o ON o.OrganizationId = b.OrganizationId
    LEFT JOIN Core.Location l ON l.LocationId = b.LocationId
    LEFT JOIN Security.UserAccount mu ON mu.UserId = b.ModifiedBy
    LEFT JOIN Security.UserAccount cu ON cu.UserId = b.CreatedBy
    WHERE b.TenantId = @TenantId AND (@IncludeInactive = 1 OR b.IsActive = 1)
    ORDER BY b.Name, b.Code;
END;
GO
