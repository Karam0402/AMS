/*
  What a user can do once their roles are combined: for each product the organisation has, the highest level any of
  their roles gives (roles add up, nothing takes access away) and which roles give it. Administrators get Full in
  every product. Result 1: IsAdministrator. Result 2: ProductCode, ProductName, Level (0 = none), FromRoles.
  Result 3: permissions given one by one by their roles, beyond their levels, with the role that gives each.
*/
CREATE OR ALTER PROCEDURE Security.usp_User_EffectiveAccess
    @TargetPublicId  UNIQUEIDENTIFIER,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @Target BIGINT = (SELECT UserId FROM Security.UserAccount WHERE TenantId = @TenantId AND PublicId = @TargetPublicId AND IsDeleted = 0);
    IF @Target IS NULL
        THROW 51101, 'USER_NOT_FOUND|The user was not found.', 1;

    DECLARE @IsAdmin BIT = CASE WHEN EXISTS (
        SELECT 1 FROM Security.UserRole AS ur JOIN Security.Role AS r ON r.RoleId = ur.RoleId
        WHERE ur.UserId = @Target AND r.IsAdministrator = 1 AND r.IsDeleted = 0) THEN 1 ELSE 0 END;
    SELECT @IsAdmin AS IsAdministrator;

    DECLARE @Today DATE = CAST(SYSUTCDATETIME() AS DATE);
    SELECT pr.Code AS ProductCode, pr.Name AS ProductName,
           CASE WHEN @IsAdmin = 1 THEN 4 ELSE ISNULL(MAX(x.Level), 0) END AS Level,
           STRING_AGG(CASE WHEN x.Level = best.Level THEN r.Name END, N', ') AS FromRoles
    FROM Core.TenantProduct AS tp
    JOIN Core.Product AS pr ON pr.ProductId = tp.ProductId AND pr.IsActive = 1
    LEFT JOIN (Security.RoleProduct AS x
               JOIN Security.Role AS r ON r.RoleId = x.RoleId AND r.IsDeleted = 0
               JOIN Security.UserRole AS ur ON ur.RoleId = r.RoleId AND ur.UserId = @Target)
           ON x.ProductId = pr.ProductId
    OUTER APPLY (SELECT MAX(x2.Level) AS Level FROM Security.RoleProduct AS x2
                 JOIN Security.Role AS r2 ON r2.RoleId = x2.RoleId AND r2.IsDeleted = 0
                 JOIN Security.UserRole AS ur2 ON ur2.RoleId = r2.RoleId AND ur2.UserId = @Target
                 WHERE x2.ProductId = pr.ProductId) AS best
    WHERE tp.TenantId = @TenantId
      AND (tp.ValidFrom IS NULL OR tp.ValidFrom <= @Today) AND (tp.ValidTo IS NULL OR tp.ValidTo >= @Today)
    GROUP BY pr.Code, pr.Name, pr.SortOrder, best.Level
    ORDER BY pr.SortOrder;

    SELECT p.Code AS PermissionCode, p.Description, STRING_AGG(r.Name, N', ') AS FromRoles
    FROM Security.UserRole AS ur
    JOIN Security.Role AS r ON r.RoleId = ur.RoleId AND r.IsDeleted = 0 AND r.IsAdministrator = 0
    JOIN Security.RolePermission AS rp ON rp.RoleId = r.RoleId
    JOIN Security.Permission AS p ON p.PermissionId = rp.PermissionId AND p.IsActive = 1
    WHERE ur.UserId = @Target AND @IsAdmin = 0
    GROUP BY p.Code, p.Description
    ORDER BY p.Code;
END;
GO
