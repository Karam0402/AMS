/*
  The products the organisation has today, for the role screen, with the permissions each level gives.
  Each permission row carries the lowest level that gives it: a level gives its own rows and those of the levels below.
*/
CREATE OR ALTER PROCEDURE Security.usp_ProductLevel_List
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @Today DATE = CAST(SYSUTCDATETIME() AS DATE);
    SELECT pr.Code AS ProductCode, pr.Name AS ProductName, pr.Description AS ProductDescription, pr.SortOrder,
           pp.PermissionCode, pp.Level
    FROM Core.TenantProduct AS tp
    JOIN Core.Product AS pr ON pr.ProductId = tp.ProductId AND pr.IsActive = 1
    LEFT JOIN Core.ProductPermission AS pp ON pp.ProductId = pr.ProductId
    LEFT JOIN Security.Permission AS p ON p.Code = pp.PermissionCode
    WHERE tp.TenantId = @TenantId
      AND (tp.ValidFrom IS NULL OR tp.ValidFrom <= @Today) AND (tp.ValidTo IS NULL OR tp.ValidTo >= @Today)
      AND (pp.PermissionCode IS NULL OR p.IsActive = 1)
    ORDER BY pr.SortOrder, pr.Code, pp.Level, pp.PermissionCode;
END;
GO
