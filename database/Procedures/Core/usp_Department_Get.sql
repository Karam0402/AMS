/* One department with its parent, organisation, extra fields and row version. */
CREATE OR ALTER PROCEDURE Core.usp_Department_Get
    @Code           NVARCHAR(50),
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    IF NOT EXISTS (SELECT 1 FROM Core.Department WHERE TenantId = @TenantId AND Code = @Code AND IsDeleted = 0)
        THROW 51401, 'DEPARTMENT_NOT_FOUND|The department was not found.', 1;

    SELECT x.Code, x.Name, x.Depth, x.IsActive, p.Code AS ParentCode, p.Name AS ParentName,
           o.Code AS OrganizationCode, o.Name AS OrganizationName, x.ExtraJson,
           CAST(CASE WHEN EXISTS (SELECT 1 FROM Core.Department AS c WHERE c.TenantId = @TenantId AND c.ParentDepartmentId = x.DepartmentId AND c.IsDeleted = 0) THEN 1 ELSE 0 END AS BIT) AS HasChildren,
           x.CreatedAt, x.ModifiedAt, x.RowVer
    FROM Core.Department AS x
    LEFT JOIN Core.Department AS p ON p.DepartmentId = x.ParentDepartmentId
    LEFT JOIN Core.Organization AS o ON o.OrganizationId = x.OrganizationId
    WHERE x.TenantId = @TenantId AND x.Code = @Code AND x.IsDeleted = 0;
END;
GO
