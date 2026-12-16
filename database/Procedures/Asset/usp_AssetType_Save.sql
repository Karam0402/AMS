/* Creates or updates an asset type by code. Returns Created. */
CREATE OR ALTER PROCEDURE Asset.usp_AssetType_Save
    @Code            NVARCHAR(50),
    @Name            NVARCHAR(200),
    @CategoryCode    NVARCHAR(50),
    @FormCode        NVARCHAR(30) = NULL,
    @Description     NVARCHAR(500) = NULL,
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

    DECLARE @CategoryId INT = (SELECT CategoryId FROM Asset.Category WHERE TenantId = @TenantId AND Code = @CategoryCode);
    IF @CategoryId IS NULL THROW 50404, 'UNKNOWN_CATEGORY|The category does not exist.', 1;
    IF @FormCode IS NOT NULL AND NOT EXISTS (SELECT 1 FROM Configuration.Form WHERE TenantId = @TenantId AND Code = @FormCode)
        THROW 50405, 'UNKNOWN_FORM|The custom-field form does not exist.', 1;

    BEGIN TRANSACTION;
    DECLARE @Id INT, @RowVer BINARY(8), @OldName NVARCHAR(200), @OldForm NVARCHAR(30);
    SELECT @Id = AssetTypeId, @RowVer = RowVer, @OldName = Name, @OldForm = FormCode
    FROM Asset.AssetType WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND Code = @Code;
    IF @Id IS NOT NULL AND @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52402, 'ASSET_TYPE_CHANGED|Someone else changed this asset type. Reload and try again.', 1;

    DECLARE @Created BIT = 0, @Action VARCHAR(20) = 'Update';
    IF @Id IS NULL
    BEGIN
        INSERT INTO Asset.AssetType (TenantId, Code, Name, CategoryId, FormCode, Description, IsActive, CreatedBy)
        VALUES (@TenantId, @Code, @Name, @CategoryId, @FormCode, @Description, @IsActive, @UserId);
        SET @Created = 1; SET @Action = 'Create';
    END
    ELSE
        UPDATE Asset.AssetType
        SET Name = @Name, CategoryId = @CategoryId, FormCode = @FormCode, Description = @Description, IsActive = @IsActive,
            ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
        WHERE AssetTypeId = @Id;

    DECLARE @New NVARCHAR(MAX) = (SELECT @Name AS name, @CategoryCode AS categoryCode, @FormCode AS formCode, @IsActive AS isActive FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    DECLARE @Old NVARCHAR(MAX) = CASE WHEN @Id IS NULL THEN NULL ELSE (SELECT @OldName AS name, @OldForm AS formCode FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES) END;
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Asset', @EntityType = N'AssetType', @EntityId = @Code, @Action = @Action,
         @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT @Created AS Created;
END;
GO
