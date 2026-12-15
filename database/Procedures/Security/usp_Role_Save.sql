/*
  Creates or updates a role and replaces its permissions.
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
            EXCEPT
            SELECT rp.PermissionId FROM Security.UserRole AS ur
            JOIN Security.Role AS r ON r.RoleId = ur.RoleId AND r.IsDeleted = 0
            JOIN Security.RolePermission AS rp ON rp.RoleId = r.RoleId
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
            UPDATE Security.Role SET Name = @Name, Description = @Description, IsDeleted = 0, IsSystem = 0,
                ModifiedBy = @UserId, ModifiedAt = @Now WHERE RoleId = @RoleId;
        END;
    END
    ELSE
    BEGIN
        SET @Old = (SELECT r.Name AS name, r.Description AS description,
                           JSON_QUERY((SELECT N'[' + STRING_AGG(N'"' + STRING_ESCAPE(p.Code, 'json') + N'"', N',') WITHIN GROUP (ORDER BY p.Code) + N']'
                                       FROM Security.RolePermission AS rp JOIN Security.Permission AS p ON p.PermissionId = rp.PermissionId
                                       WHERE rp.RoleId = r.RoleId)) AS permissions
                    FROM Security.Role AS r WHERE r.RoleId = @RoleId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
        UPDATE Security.Role SET Name = @Name, Description = @Description, ModifiedBy = @UserId, ModifiedAt = @Now
        WHERE RoleId = @RoleId;
    END;

    DELETE rp FROM Security.RolePermission AS rp
    WHERE rp.RoleId = @RoleId AND NOT EXISTS (SELECT 1 FROM @Perms AS p WHERE p.PermissionId = rp.PermissionId);
    INSERT INTO Security.RolePermission (TenantId, RoleId, PermissionId, CreatedBy, CreatedAt)
    SELECT @TenantId, @RoleId, p.PermissionId, @UserId, @Now FROM @Perms AS p
    WHERE NOT EXISTS (SELECT 1 FROM Security.RolePermission AS rp WHERE rp.RoleId = @RoleId AND rp.PermissionId = p.PermissionId);

    DECLARE @New NVARCHAR(MAX) = (
        SELECT r.Name AS name, r.Description AS description,
               JSON_QUERY((SELECT N'[' + STRING_AGG(N'"' + STRING_ESCAPE(p.Code, 'json') + N'"', N',') WITHIN GROUP (ORDER BY p.Code) + N']'
                           FROM Security.RolePermission AS rp JOIN Security.Permission AS p ON p.PermissionId = rp.PermissionId
                           WHERE rp.RoleId = r.RoleId)) AS permissions
        FROM Security.Role AS r WHERE r.RoleId = @RoleId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    DECLARE @Action VARCHAR(20) = CASE WHEN @Created = 1 THEN 'Create' ELSE 'Update' END;
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Platform', @EntityType = N'Role', @EntityId = @RoleCode, @Action = @Action,
        @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;

    SELECT @Created AS Created;
END;
GO
