/*
  Phase 7: Reporting.
  - Helper functions that expand a location, department or category code to everything below it.
  - Permission Reporting.Reports.View: open the reports page and export. Each report also needs the read permission of
    the module it reports on (checked by the API).
*/
CREATE OR ALTER FUNCTION Reporting.fn_LocationTree (@TenantId INT, @Code NVARCHAR(50))
RETURNS TABLE
AS
RETURN
    WITH t AS (SELECT LocationId FROM Core.Location WHERE TenantId = @TenantId AND Code = @Code AND IsDeleted = 0
               UNION ALL SELECT l.LocationId FROM Core.Location l INNER JOIN t ON l.ParentLocationId = t.LocationId WHERE l.TenantId = @TenantId AND l.IsDeleted = 0)
    SELECT LocationId FROM t;
GO

CREATE OR ALTER FUNCTION Reporting.fn_DepartmentTree (@TenantId INT, @Code NVARCHAR(50))
RETURNS TABLE
AS
RETURN
    WITH t AS (SELECT DepartmentId FROM Core.Department WHERE TenantId = @TenantId AND Code = @Code AND IsDeleted = 0
               UNION ALL SELECT d.DepartmentId FROM Core.Department d INNER JOIN t ON d.ParentDepartmentId = t.DepartmentId WHERE d.TenantId = @TenantId AND d.IsDeleted = 0)
    SELECT DepartmentId FROM t;
GO

CREATE OR ALTER FUNCTION Reporting.fn_CategoryTree (@TenantId INT, @Code NVARCHAR(50))
RETURNS TABLE
AS
RETURN
    WITH t AS (SELECT CategoryId FROM Asset.Category WHERE TenantId = @TenantId AND Code = @Code
               UNION ALL SELECT c.CategoryId FROM Asset.Category c INNER JOIN t ON c.ParentCategoryId = t.CategoryId WHERE c.TenantId = @TenantId)
    SELECT CategoryId FROM t;
GO

MERGE Security.Permission AS target
USING (VALUES
    (N'Reporting.Reports.View', N'Reporting', N'Open dashboards and reports and export them to Excel, PDF or CSV (each report also needs the module''s read permission)')
) AS source (Code, Module, Description)
ON target.Code = source.Code
WHEN MATCHED THEN UPDATE SET Module = source.Module, Description = source.Description, IsActive = 1
WHEN NOT MATCHED THEN INSERT (Code, Module, Description) VALUES (source.Code, source.Module, source.Description);
GO
