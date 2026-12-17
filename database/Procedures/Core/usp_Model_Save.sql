/* Creates or updates an asset model by code. Brand and category are optional codes from their masters. Returns Created. */
CREATE OR ALTER PROCEDURE Core.usp_Model_Save
    @Code            NVARCHAR(50),
    @Name            NVARCHAR(200),
    @CategoryCode    NVARCHAR(50) = NULL,
    @BrandCode       NVARCHAR(50) = NULL,
    @ModelNumber     NVARCHAR(100) = NULL,
    @Description     NVARCHAR(1000) = NULL,
    @IsActive        BIT = 1,
    @ExpectedRowVer  BINARY(8) = NULL,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @CategoryId INT = NULL, @BrandId INT = NULL;
    IF @BrandCode IS NOT NULL
    BEGIN
        SELECT @BrandId = BrandId FROM Core.Brand WHERE TenantId = @TenantId AND Code = @BrandCode;
        IF @BrandId IS NULL THROW 51473, 'UNKNOWN_BRAND|That brand does not exist.', 1;
    END;
    IF @CategoryCode IS NOT NULL
    BEGIN
        SELECT @CategoryId = CategoryId FROM Core.Category WHERE TenantId = @TenantId AND Code = @CategoryCode;
        IF @CategoryId IS NULL THROW 51472, 'UNKNOWN_CATEGORY|That category does not exist.', 1;
    END;

    BEGIN TRANSACTION;
    DECLARE @Id INT, @RowVer BINARY(8), @Old NVARCHAR(MAX);
    SELECT @Id = m.ModelId, @RowVer = m.RowVer,
           @Old = (SELECT m.Name AS name, br.Code AS brand, c.Code AS category, m.ModelNumber AS modelNumber,
                          m.Description AS description, m.IsActive AS isActive
                   FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES)
    FROM Core.Model m WITH (UPDLOCK, HOLDLOCK)
    LEFT JOIN Core.Brand br ON br.BrandId = m.BrandId
    LEFT JOIN Core.Category c ON c.CategoryId = m.CategoryId
    WHERE m.TenantId = @TenantId AND m.Code = @Code;
    IF @Id IS NOT NULL AND @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52471, 'MODEL_CHANGED|Someone else changed this model. Reload and try again.', 1;

    DECLARE @Created BIT = 0, @Action VARCHAR(20) = 'Update';
    IF @Id IS NULL
    BEGIN
        INSERT INTO Core.Model (TenantId, Code, Name, CategoryId, BrandId, ModelNumber, Description, IsActive, CreatedBy)
        VALUES (@TenantId, @Code, @Name, @CategoryId, @BrandId, @ModelNumber, @Description, @IsActive, @UserId);
        SET @Created = 1; SET @Action = 'Create'; SET @Old = NULL;
    END
    ELSE
        UPDATE Core.Model
        SET Name = @Name, CategoryId = @CategoryId, BrandId = @BrandId, ModelNumber = @ModelNumber, Description = @Description,
            IsActive = @IsActive, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
        WHERE ModelId = @Id;

    DECLARE @New NVARCHAR(MAX) = (SELECT @Name AS name, @BrandCode AS brand, @CategoryCode AS category, @ModelNumber AS modelNumber,
               @Description AS description, @IsActive AS isActive
        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Platform', @EntityType = N'Model', @EntityId = @Code, @Action = @Action,
         @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT @Created AS Created;
END;
GO
