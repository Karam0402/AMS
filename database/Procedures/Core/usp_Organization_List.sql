/* Organisations of the tenant (a flat list: companies, branches or legal entities). */
CREATE OR ALTER PROCEDURE Core.usp_Organization_List
    @IncludeInactive BIT = 0,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT o.Code, o.Name, o.IsActive, o.ExtraJson, o.RowVer,
           (SELECT COUNT(*) FROM Core.Department AS d WHERE d.OrganizationId = o.OrganizationId AND d.IsDeleted = 0) AS DepartmentCount,
           (SELECT COUNT(*) FROM Core.Location AS l WHERE l.OrganizationId = o.OrganizationId AND l.IsDeleted = 0) AS LocationCount
    FROM Core.Organization AS o
    WHERE o.TenantId = @TenantId AND o.IsDeleted = 0 AND (@IncludeInactive = 1 OR o.IsActive = 1)
    ORDER BY o.Name, o.Code;
END;
GO
