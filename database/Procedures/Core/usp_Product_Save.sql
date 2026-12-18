/*
  Creates or updates a product by code, with its menus (@MenuCodesJson) and the organisations that have it
  (@TenantCodesJson), both JSON arrays of codes that replace the old lists. Returns Created. SYSTEM organisation only.
*/
CREATE OR ALTER PROCEDURE Core.usp_Product_Save
    @Code             VARCHAR(50),
    @Name             NVARCHAR(100),
    @Description      NVARCHAR(500) = NULL,
    @SortOrder        INT = 0,
    @IsActive         BIT = 1,
    @MenuCodesJson    NVARCHAR(MAX) = NULL,
    @TenantCodesJson  NVARCHAR(MAX) = NULL,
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
    IF (@MenuCodesJson IS NOT NULL AND ISJSON(@MenuCodesJson) = 0) OR (@TenantCodesJson IS NOT NULL AND ISJSON(@TenantCodesJson) = 0)
        THROW 50165, 'INVALID_CODES|The codes are not valid.', 1;

    DECLARE @Menus TABLE (MenuId INT PRIMARY KEY);
    DECLARE @Tenants TABLE (TenantId INT PRIMARY KEY);
    INSERT INTO @Menus SELECT DISTINCT m.MenuId FROM OPENJSON(ISNULL(@MenuCodesJson, N'[]')) j JOIN Core.Menu m ON m.Code = j.value;
    IF (SELECT COUNT(DISTINCT j.value) FROM OPENJSON(ISNULL(@MenuCodesJson, N'[]')) j) <> (SELECT COUNT(*) FROM @Menus)
        THROW 50166, 'UNKNOWN_MENU|A menu does not exist.', 1;
    INSERT INTO @Tenants SELECT DISTINCT t.TenantId FROM OPENJSON(ISNULL(@TenantCodesJson, N'[]')) j JOIN Core.Tenant t ON t.Code = j.value;
    IF (SELECT COUNT(DISTINCT j.value) FROM OPENJSON(ISNULL(@TenantCodesJson, N'[]')) j) <> (SELECT COUNT(*) FROM @Tenants)
        THROW 50167, 'UNKNOWN_TENANT|An organisation does not exist.', 1;

    BEGIN TRANSACTION;
    DECLARE @Id INT, @RowVer BINARY(8), @Old NVARCHAR(MAX);
    SELECT @Id = ProductId, @RowVer = RowVer,
           @Old = (SELECT Name AS name, Description AS description, SortOrder AS sortOrder, IsActive AS isActive,
                          (SELECT STRING_AGG(m.Code, ',') FROM Core.ProductMenu pm JOIN Core.Menu m ON m.MenuId = pm.MenuId WHERE pm.ProductId = p.ProductId) AS menus,
                          (SELECT STRING_AGG(t.Code, ',') FROM Core.TenantProduct tp JOIN Core.Tenant t ON t.TenantId = tp.TenantId WHERE tp.ProductId = p.ProductId) AS organisations
                   FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES)
    FROM Core.Product p WITH (UPDLOCK, HOLDLOCK)
    WHERE Code = @Code;
    IF @Id IS NOT NULL AND @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52475, 'PRODUCT_CHANGED|Someone else changed this product. Reload and try again.', 1;

    DECLARE @Created BIT = 0, @Action VARCHAR(20) = 'Update';
    IF @Id IS NULL
    BEGIN
        INSERT INTO Core.Product (Code, Name, Description, SortOrder, IsActive, CreatedBy)
        VALUES (@Code, @Name, @Description, @SortOrder, @IsActive, @UserId);
        SET @Id = SCOPE_IDENTITY(); SET @Created = 1; SET @Action = 'Create'; SET @Old = NULL;
    END
    ELSE
        UPDATE Core.Product
        SET Name = @Name, Description = @Description, SortOrder = @SortOrder, IsActive = @IsActive, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
        WHERE ProductId = @Id;

    DELETE FROM Core.ProductMenu WHERE ProductId = @Id AND MenuId NOT IN (SELECT MenuId FROM @Menus);
    INSERT INTO Core.ProductMenu (ProductId, MenuId)
    SELECT @Id, x.MenuId FROM @Menus x WHERE NOT EXISTS (SELECT 1 FROM Core.ProductMenu pm WHERE pm.ProductId = @Id AND pm.MenuId = x.MenuId);

    DELETE FROM Core.TenantProduct WHERE ProductId = @Id AND TenantId NOT IN (SELECT TenantId FROM @Tenants);
    INSERT INTO Core.TenantProduct (TenantId, ProductId, CreatedBy)
    SELECT x.TenantId, @Id, @UserId FROM @Tenants x WHERE NOT EXISTS (SELECT 1 FROM Core.TenantProduct tp WHERE tp.ProductId = @Id AND tp.TenantId = x.TenantId);

    DECLARE @New NVARCHAR(MAX) = (SELECT @Name AS name, @Description AS description, @SortOrder AS sortOrder, @IsActive AS isActive,
        (SELECT STRING_AGG(m.Code, ',') FROM @Menus x JOIN Core.Menu m ON m.MenuId = x.MenuId) AS menus,
        (SELECT STRING_AGG(t.Code, ',') FROM @Tenants x JOIN Core.Tenant t ON t.TenantId = x.TenantId) AS organisations
        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'System', @EntityType = N'Product', @EntityId = @Code, @Action = @Action,
         @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT @Created AS Created;
END;
GO
