/*
  Creates or updates a menu option by code, with its parent (the hierarchy) and the permissions that show it
  (@PermissionsJson, a JSON array of permission codes; they replace the old ones). Returns Created. SYSTEM organisation only.
*/
CREATE OR ALTER PROCEDURE Core.usp_Menu_Save
    @Code             VARCHAR(50),
    @Label            NVARCHAR(100),
    @ParentCode       VARCHAR(50) = NULL,
    @Route            NVARCHAR(200) = NULL,
    @Icon             VARCHAR(50) = NULL,
    @SortOrder        INT = 0,
    @ExactMatch       BIT = 0,
    @IsActive         BIT = 1,
    @PermissionsJson  NVARCHAR(MAX) = NULL,
    @ExpectedRowVer   BINARY(8) = NULL,
    @TenantId         INT,
    @UserId           BIGINT,
    @CorrelationId    VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF NOT EXISTS (SELECT 1 FROM Core.Tenant WHERE TenantId = @TenantId AND Code = N'SYSTEM')
        THROW 53151, 'SYSTEM_ONLY|Only the SYSTEM organisation can manage menus and products.', 1;
    IF @PermissionsJson IS NOT NULL AND ISJSON(@PermissionsJson) = 0
        THROW 50160, 'INVALID_PERMISSIONS|The permissions are not valid.', 1;
    IF @Route IS NOT NULL AND @Route NOT LIKE N'/%'
        THROW 50161, 'INVALID_ROUTE|A page address starts with /, for example /assets.', 1;

    DECLARE @Perms TABLE (Code NVARCHAR(150) PRIMARY KEY);
    INSERT INTO @Perms (Code) SELECT DISTINCT LTRIM(RTRIM(j.value)) FROM OPENJSON(ISNULL(@PermissionsJson, N'[]')) j WHERE LTRIM(RTRIM(j.value)) <> N'';
    IF EXISTS (SELECT 1 FROM @Perms x WHERE NOT EXISTS (SELECT 1 FROM Security.Permission p WHERE p.Code = x.Code))
        THROW 50162, 'UNKNOWN_PERMISSION|A permission does not exist.', 1;

    BEGIN TRANSACTION;
    DECLARE @Id INT, @RowVer BINARY(8), @Old NVARCHAR(MAX), @ParentId INT = NULL;
    SELECT @Id = MenuId, @RowVer = RowVer,
           @Old = (SELECT Label AS label, (SELECT Code FROM Core.Menu WHERE MenuId = m.ParentMenuId) AS parentCode, Route AS route, Icon AS icon,
                          SortOrder AS sortOrder, ExactMatch AS exactMatch, IsActive AS isActive,
                          (SELECT STRING_AGG(PermissionCode, N',') FROM Core.MenuPermission WHERE MenuId = m.MenuId) AS permissions
                   FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES)
    FROM Core.Menu m WITH (UPDLOCK, HOLDLOCK)
    WHERE Code = @Code;
    IF @Id IS NOT NULL AND @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52474, 'MENU_CHANGED|Someone else changed this menu. Reload and try again.', 1;

    IF @ParentCode IS NOT NULL
    BEGIN
        SET @ParentId = (SELECT MenuId FROM Core.Menu WHERE Code = @ParentCode);
        IF @ParentId IS NULL THROW 50163, 'UNKNOWN_PARENT_MENU|The parent menu does not exist.', 1;
        -- The parent cannot be the menu itself or anything below it.
        IF @Id IS NOT NULL
        BEGIN
            DECLARE @Walk INT = @ParentId, @Steps INT = 0;
            WHILE @Walk IS NOT NULL AND @Steps < 20
            BEGIN
                IF @Walk = @Id THROW 50164, 'MENU_CYCLE|A menu cannot sit under itself or under one of its own sub-menus.', 1;
                SELECT @Walk = ParentMenuId FROM Core.Menu WHERE MenuId = @Walk;
                SET @Steps += 1;
            END;
        END;
    END;

    DECLARE @Created BIT = 0, @Action VARCHAR(20) = 'Update';
    IF @Id IS NULL
    BEGIN
        INSERT INTO Core.Menu (Code, Label, ParentMenuId, Route, Icon, SortOrder, ExactMatch, IsActive, CreatedBy)
        VALUES (@Code, @Label, @ParentId, @Route, @Icon, @SortOrder, @ExactMatch, @IsActive, @UserId);
        SET @Id = SCOPE_IDENTITY(); SET @Created = 1; SET @Action = 'Create'; SET @Old = NULL;
    END
    ELSE
        UPDATE Core.Menu
        SET Label = @Label, ParentMenuId = @ParentId, Route = @Route, Icon = @Icon, SortOrder = @SortOrder, ExactMatch = @ExactMatch,
            IsActive = @IsActive, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
        WHERE MenuId = @Id;

    DELETE FROM Core.MenuPermission WHERE MenuId = @Id AND PermissionCode NOT IN (SELECT Code FROM @Perms);
    INSERT INTO Core.MenuPermission (MenuId, PermissionCode)
    SELECT @Id, x.Code FROM @Perms x WHERE NOT EXISTS (SELECT 1 FROM Core.MenuPermission mp WHERE mp.MenuId = @Id AND mp.PermissionCode = x.Code);

    DECLARE @New NVARCHAR(MAX) = (SELECT @Label AS label, @ParentCode AS parentCode, @Route AS route, @Icon AS icon, @SortOrder AS sortOrder,
        @ExactMatch AS exactMatch, @IsActive AS isActive, (SELECT STRING_AGG(Code, N',') FROM @Perms) AS permissions
        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'System', @EntityType = N'Menu', @EntityId = @Code, @Action = @Action,
         @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT @Created AS Created;
END;
GO
