/* Creates or updates a category by code. Parent must exist; no cycles; at most 5 levels. Returns Created. */
CREATE OR ALTER PROCEDURE Asset.usp_Category_Save
    @Code             NVARCHAR(50),
    @Name             NVARCHAR(200),
    @ParentCode       NVARCHAR(50) = NULL,
    @UsefulLifeMonths INT = NULL,
    @Description      NVARCHAR(500) = NULL,
    @IsActive         BIT = 1,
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
    IF @ParentCode = @Code
        THROW 50401, 'TREE_CYCLE|A category cannot be inside itself.', 1;

    BEGIN TRANSACTION;
    DECLARE @Id INT, @RowVer BINARY(8), @OldName NVARCHAR(200), @OldParent INT, @OldActive BIT;
    SELECT @Id = CategoryId, @RowVer = RowVer, @OldName = Name, @OldParent = ParentCategoryId, @OldActive = IsActive
    FROM Asset.Category WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND Code = @Code;
    IF @Id IS NOT NULL AND @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52401, 'CATEGORY_CHANGED|Someone else changed this category. Reload and try again.', 1;

    DECLARE @ParentId INT = NULL, @Depth TINYINT = 1;
    IF @ParentCode IS NOT NULL
    BEGIN
        SELECT @ParentId = CategoryId, @Depth = Depth + 1 FROM Asset.Category WHERE TenantId = @TenantId AND Code = @ParentCode;
        IF @ParentId IS NULL THROW 50402, 'UNKNOWN_PARENT|The parent category does not exist.', 1;
        IF @Depth > 5 THROW 50403, 'TREE_TOO_DEEP|Categories can be at most 5 levels deep.', 1;
        IF @Id IS NOT NULL
        BEGIN
            -- The new parent must not be this category or anything below it.
            WITH Below AS (
                SELECT CategoryId FROM Asset.Category WHERE CategoryId = @Id
                UNION ALL
                SELECT c.CategoryId FROM Asset.Category c INNER JOIN Below b ON c.ParentCategoryId = b.CategoryId WHERE c.TenantId = @TenantId)
            SELECT @ParentId = CASE WHEN EXISTS (SELECT 1 FROM Below WHERE CategoryId = @ParentId) THEN -1 ELSE @ParentId END;
            IF @ParentId = -1 THROW 50401, 'TREE_CYCLE|A category cannot be inside itself or anything below it.', 1;
            IF EXISTS (SELECT 1 FROM Asset.Category WHERE TenantId = @TenantId AND ParentCategoryId = @Id) AND @Depth >= 5
                THROW 50403, 'TREE_TOO_DEEP|Categories can be at most 5 levels deep.', 1;
        END;
    END;

    DECLARE @Created BIT = 0, @Action VARCHAR(20) = 'Update';
    IF @Id IS NULL
    BEGIN
        INSERT INTO Asset.Category (TenantId, Code, Name, ParentCategoryId, Depth, UsefulLifeMonths, Description, IsActive, CreatedBy)
        VALUES (@TenantId, @Code, @Name, @ParentId, @Depth, @UsefulLifeMonths, @Description, @IsActive, @UserId);
        SET @Created = 1; SET @Action = 'Create';
    END
    ELSE
        UPDATE Asset.Category
        SET Name = @Name, ParentCategoryId = @ParentId, Depth = @Depth, UsefulLifeMonths = @UsefulLifeMonths, Description = @Description,
            IsActive = @IsActive, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
        WHERE CategoryId = @Id;

    DECLARE @New NVARCHAR(MAX) = (SELECT @Name AS name, @ParentCode AS parentCode, @UsefulLifeMonths AS usefulLifeMonths, @IsActive AS isActive FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    DECLARE @Old NVARCHAR(MAX) = CASE WHEN @Id IS NULL THEN NULL ELSE (SELECT @OldName AS name, @OldActive AS isActive FOR JSON PATH, WITHOUT_ARRAY_WRAPPER) END;
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Asset', @EntityType = N'Category', @EntityId = @Code, @Action = @Action,
         @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT @Created AS Created;
END;
GO
