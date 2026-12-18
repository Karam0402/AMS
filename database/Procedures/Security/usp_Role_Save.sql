/*
  Creates or updates a role and replaces its product levels and its single permissions.
  @ProductLevelsJson: [{"product":"ASSET","level":2}, ...], level 1 View, 2 Use, 3 Manage, 4 Full; only products the
  organisation has. @PermissionCodesJson: permissions given one by one on top of the levels ("Customise"); those
  a level already gives are dropped. NULL @ProductLevelsJson keeps the old behaviour (permissions only, no levels).
  Guards: the Administrator role (IsAdministrator = 1) cannot be edited; permissions must be in the tenant's visible
  catalogue (see usp_Permission_List); a caller who is not an administrator can only grant permissions they hold,
  and cannot change a role they hold themselves. @ExpectedRowVer guards against overwriting someone else's change.
  Returns Created (bit).
*/
CREATE OR ALTER PROCEDURE Security.usp_Role_Save
    @RoleCode            NVARCHAR(50),
    @Name                NVARCHAR(100),
    @Description         NVARCHAR(500) = NULL,
    @PermissionCodesJson NVARCHAR(MAX),
    @ProductLevelsJson   NVARCHAR(MAX) = NULL,
    @ExpectedRowVer      BINARY(8) = NULL,
    @TenantId            INT,
    @UserId              BIGINT,
    @CorrelationId       VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF ISJSON(@PermissionCodesJson) = 0
        THROW 50105, 'INVALID_PERMISSIONS|Permissions must be a JSON array of permission codes.', 1;

    IF @ProductLevelsJson IS NOT NULL AND ISJSON(@ProductLevelsJson) = 0
        THROW 50107, 'INVALID_PRODUCTS|Product levels must be a JSON array.', 1;

    DECLARE @Levels TABLE (ProductId INT PRIMARY KEY, Level TINYINT NOT NULL);
    DECLARE @WantedLevels TABLE (ProductCode NVARCHAR(50), Level INT);
    INSERT INTO @WantedLevels (ProductCode, Level)
    SELECT j.product, j.level FROM OPENJSON(ISNULL(@ProductLevelsJson, N'[]')) WITH (product NVARCHAR(50) '$.product', level INT '$.level') AS j
    WHERE j.level > 0;
    IF EXISTS (SELECT 1 FROM @WantedLevels WHERE Level > 4)
        THROW 50108, 'INVALID_LEVEL|A product level is 1 (View), 2 (Use), 3 (Manage) or 4 (Full).', 1;
    DECLARE @Today DATE = CAST(SYSUTCDATETIME() AS DATE);
    INSERT INTO @Levels (ProductId, Level)
    SELECT pr.ProductId, MAX(w.Level)
    FROM @WantedLevels AS w
    JOIN Core.Product AS pr ON pr.Code = w.ProductCode AND pr.IsActive = 1
    JOIN Core.TenantProduct AS tp ON tp.TenantId = @TenantId AND tp.ProductId = pr.ProductId
         AND (tp.ValidFrom IS NULL OR tp.ValidFrom <= @Today) AND (tp.ValidTo IS NULL OR tp.ValidTo >= @Today)
    GROUP BY pr.ProductId;
    IF (SELECT COUNT(*) FROM @Levels) <> (SELECT COUNT(DISTINCT ProductCode) FROM @WantedLevels)
        THROW 50109, 'UNKNOWN_PRODUCT|One or more products do not exist or are not part of your organisation''s plan.', 1;

    DECLARE @IsSystemTenant BIT = CASE WHEN EXISTS (SELECT 1 FROM Core.Tenant WHERE TenantId = @TenantId AND Code = N'SYSTEM') THEN 1 ELSE 0 END;

    DECLARE @Wanted TABLE (Code NVARCHAR(150) PRIMARY KEY);
    INSERT INTO @Wanted (Code) SELECT DISTINCT CAST(j.value AS NVARCHAR(150)) FROM OPENJSON(@PermissionCodesJson) AS j;

    DECLARE @Perms TABLE (PermissionId INT PRIMARY KEY);
    INSERT INTO @Perms (PermissionId)
    SELECT p.PermissionId
    FROM Security.Permission AS p JOIN @Wanted AS w ON w.Code = p.Code
    WHERE p.IsActive = 1
      AND (LEFT(p.Code, 7) <> N'System.' OR @IsSystemTenant = 1)
      AND (LEFT(p.Code, 5) <> N'Form.'
           OR EXISTS (SELECT 1 FROM Configuration.Form AS f
                      WHERE f.TenantId = @TenantId AND LEFT(p.Code, LEN(f.Code) + 6) = N'Form.' + f.Code + N'.'))
      AND (LEFT(p.Code, 4) <> N'Dyn.'
           OR EXISTS (SELECT 1 FROM Configuration.ApiEndpoint AS e
                      WHERE e.TenantId = @TenantId AND p.Code = N'Dyn.' + e.Code + N'.Execute'));
    IF (SELECT COUNT(*) FROM @Perms) <> (SELECT COUNT(*) FROM @Wanted)
        THROW 50106, 'UNKNOWN_PERMISSION|One or more permissions do not exist.', 1;

    -- Everything the role will give: its levels plus its single permissions.
    DECLARE @FromLevels TABLE (PermissionId INT PRIMARY KEY);
    INSERT INTO @FromLevels (PermissionId)
    SELECT DISTINCT p.PermissionId FROM @Levels AS l
    JOIN Core.ProductPermission AS pp ON pp.ProductId = l.ProductId AND pp.Level <= l.Level
    JOIN Security.Permission AS p ON p.Code = pp.PermissionCode AND p.IsActive = 1;
    DELETE FROM @Perms WHERE PermissionId IN (SELECT PermissionId FROM @FromLevels);

    DECLARE @CallerIsAdmin BIT = CASE WHEN EXISTS (
        SELECT 1 FROM Security.UserRole AS ur JOIN Security.Role AS r ON r.RoleId = ur.RoleId
        WHERE ur.UserId = @UserId AND r.IsAdministrator = 1 AND r.IsDeleted = 0) THEN 1 ELSE 0 END;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    BEGIN TRANSACTION;

    DECLARE @RoleId INT, @RowVer BINARY(8), @IsAdminRole BIT, @IsDeleted BIT;
    SELECT @RoleId = RoleId, @RowVer = RowVer, @IsAdminRole = IsAdministrator, @IsDeleted = IsDeleted
    FROM Security.Role WITH (UPDLOCK, HOLDLOCK)
    WHERE TenantId = @TenantId AND Code = @RoleCode;

    IF @IsAdminRole = 1
        THROW 53105, 'ADMIN_ROLE_LOCKED|The Administrator role always holds every permission and cannot be edited.', 1;
    IF @RoleId IS NOT NULL AND @IsDeleted = 0 AND @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52104, 'ROLE_CHANGED|Someone else changed this role. Reload and try again.', 1;

    IF @CallerIsAdmin = 0
    BEGIN
        IF @RoleId IS NOT NULL AND EXISTS (SELECT 1 FROM Security.UserRole WHERE UserId = @UserId AND RoleId = @RoleId)
            THROW 53102, 'OWN_ROLES|You cannot change a role you hold. Ask another administrator.', 1;
        IF EXISTS (
            SELECT PermissionId FROM @Perms
            UNION
            SELECT PermissionId FROM @FromLevels
            EXCEPT
            SELECT rp.PermissionId FROM Security.UserRole AS ur
            JOIN Security.Role AS r ON r.RoleId = ur.RoleId AND r.IsDeleted = 0
            CROSS APPLY Security.fn_RolePermissionIds(r.RoleId) AS rp
            WHERE ur.UserId = @UserId)
            THROW 53103, 'ROLE_ESCALATION|You can only grant permissions you hold yourself.', 1;
    END;

    DECLARE @Old NVARCHAR(MAX) = NULL, @Created BIT = 0;
    IF @RoleId IS NULL OR @IsDeleted = 1
    BEGIN
        SET @Created = 1;
        IF @RoleId IS NULL
        BEGIN
            INSERT INTO Security.Role (TenantId, Code, Name, Description, CreatedBy, CreatedAt)
            VALUES (@TenantId, @RoleCode, @Name, @Description, @UserId, @Now);
            SET @RoleId = SCOPE_IDENTITY();
        END
        ELSE
        BEGIN
            -- A deleted role's code is reused: bring the row back with the new details.
            DELETE FROM Security.RolePermission WHERE RoleId = @RoleId;
            DELETE FROM Security.RoleProduct WHERE RoleId = @RoleId;
            UPDATE Security.Role SET Name = @Name, Description = @Description, IsDeleted = 0, IsSystem = 0,
                ModifiedBy = @UserId, ModifiedAt = @Now WHERE RoleId = @RoleId;
        END;
    END
    ELSE
    BEGIN
        SET @Old = (SELECT r.Name AS name, r.Description AS description,
                           JSON_QUERY((SELECT N'[' + STRING_AGG(N'"' + STRING_ESCAPE(p.Code, 'json') + N'"', N',') WITHIN GROUP (ORDER BY p.Code) + N']'
                                       FROM Security.RolePermission AS rp JOIN Security.Permission AS p ON p.PermissionId = rp.PermissionId
                                       WHERE rp.RoleId = r.RoleId)) AS permissions,
                           JSON_QUERY((SELECT N'[' + STRING_AGG(N'"' + pr.Code + N':' + CAST(x.Level AS NVARCHAR(1)) + N'"', N',') WITHIN GROUP (ORDER BY pr.SortOrder) + N']'
                                       FROM Security.RoleProduct AS x JOIN Core.Product AS pr ON pr.ProductId = x.ProductId
                                       WHERE x.RoleId = r.RoleId)) AS products
                    FROM Security.Role AS r WHERE r.RoleId = @RoleId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
        UPDATE Security.Role SET Name = @Name, Description = @Description, ModifiedBy = @UserId, ModifiedAt = @Now
        WHERE RoleId = @RoleId;
    END;

    DELETE rp FROM Security.RolePermission AS rp
    WHERE rp.RoleId = @RoleId AND NOT EXISTS (SELECT 1 FROM @Perms AS p WHERE p.PermissionId = rp.PermissionId);
    INSERT INTO Security.RolePermission (TenantId, RoleId, PermissionId, CreatedBy, CreatedAt)
    SELECT @TenantId, @RoleId, p.PermissionId, @UserId, @Now FROM @Perms AS p
    WHERE NOT EXISTS (SELECT 1 FROM Security.RolePermission AS rp WHERE rp.RoleId = @RoleId AND rp.PermissionId = p.PermissionId);

    IF @ProductLevelsJson IS NOT NULL
    BEGIN
        DELETE x FROM Security.RoleProduct AS x
        WHERE x.RoleId = @RoleId AND NOT EXISTS (SELECT 1 FROM @Levels AS l WHERE l.ProductId = x.ProductId AND l.Level = x.Level);
        INSERT INTO Security.RoleProduct (TenantId, RoleId, ProductId, Level, CreatedBy, CreatedAt)
        SELECT @TenantId, @RoleId, l.ProductId, l.Level, @UserId, @Now FROM @Levels AS l
        WHERE NOT EXISTS (SELECT 1 FROM Security.RoleProduct AS x WHERE x.RoleId = @RoleId AND x.ProductId = l.ProductId);
    END;

    DECLARE @New NVARCHAR(MAX) = (
        SELECT r.Name AS name, r.Description AS description,
               JSON_QUERY((SELECT N'[' + STRING_AGG(N'"' + STRING_ESCAPE(p.Code, 'json') + N'"', N',') WITHIN GROUP (ORDER BY p.Code) + N']'
                           FROM Security.RolePermission AS rp JOIN Security.Permission AS p ON p.PermissionId = rp.PermissionId
                           WHERE rp.RoleId = r.RoleId)) AS permissions,
                           JSON_QUERY((SELECT N'[' + STRING_AGG(N'"' + pr.Code + N':' + CAST(x.Level AS NVARCHAR(1)) + N'"', N',') WITHIN GROUP (ORDER BY pr.SortOrder) + N']'
                                       FROM Security.RoleProduct AS x JOIN Core.Product AS pr ON pr.ProductId = x.ProductId
                                       WHERE x.RoleId = r.RoleId)) AS products
        FROM Security.Role AS r WHERE r.RoleId = @RoleId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    DECLARE @Action VARCHAR(20) = CASE WHEN @Created = 1 THEN 'Create' ELSE 'Update' END;
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Platform', @EntityType = N'Role', @EntityId = @RoleCode, @Action = @Action,
        @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;

    SELECT @Created AS Created;
END;
GO
