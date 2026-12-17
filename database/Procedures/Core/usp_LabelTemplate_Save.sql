/*
  Creates or updates a label template by code. The data source cannot change once created (its fields are in the
  design). Making a template the default clears the default flag on the others of the same source. Returns Created.
*/
CREATE OR ALTER PROCEDURE Core.usp_LabelTemplate_Save
    @Code            NVARCHAR(50),
    @Name            NVARCHAR(200),
    @SourceType      VARCHAR(20),
    @FormCode        NVARCHAR(30) = NULL,
    @Unit            VARCHAR(4),
    @Width           DECIMAL(8,2),
    @Height          DECIMAL(8,2),
    @LayoutJson      NVARCHAR(2000) = NULL,
    @DesignJson      NVARCHAR(MAX) = NULL,
    @IsDefault       BIT = 0,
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
    IF @SourceType NOT IN ('Asset', 'Location', 'Department', 'Ticket', 'Vendor', 'Form')
        THROW 50490, 'INVALID_SOURCE|Choose what the labels are for: Asset, Location, Department, Ticket, Vendor or a form.', 1;
    IF @SourceType = 'Form' AND @FormCode IS NULL
        THROW 50491, 'FORM_REQUIRED|Choose the form whose records the labels are for.', 1;
    IF @SourceType <> 'Form' SET @FormCode = NULL;
    IF @Unit NOT IN ('mm', 'in')
        THROW 50492, 'INVALID_UNIT|The unit must be mm or inch.', 1;
    IF @Width IS NULL OR @Height IS NULL OR @Width <= 0 OR @Height <= 0 OR @Width > 1000 OR @Height > 1000
        THROW 50493, 'INVALID_SIZE|Width and height must be more than 0.', 1;
    IF @DesignJson IS NOT NULL AND ISJSON(@DesignJson) = 0
        THROW 50494, 'INVALID_DESIGN|The label design could not be read.', 1;
    IF @LayoutJson IS NOT NULL AND ISJSON(@LayoutJson) = 0
        THROW 50494, 'INVALID_DESIGN|The page layout could not be read.', 1;
    IF @SourceType = 'Form' AND NOT EXISTS (SELECT 1 FROM Configuration.Form WHERE TenantId = @TenantId AND Code = @FormCode)
        THROW 51490, 'UNKNOWN_FORM|That form does not exist.', 1;

    BEGIN TRANSACTION;
    DECLARE @Id INT, @RowVer BINARY(8), @OldSource VARCHAR(20), @OldForm NVARCHAR(30), @Old NVARCHAR(MAX);
    SELECT @Id = LabelTemplateId, @RowVer = RowVer, @OldSource = SourceType, @OldForm = FormCode,
           @Old = (SELECT Name AS name, SourceType AS source, FormCode AS form, Unit AS unit, Width AS width, Height AS height,
                          IsDefault AS isDefault, IsActive AS isActive
                   FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES)
    FROM Core.LabelTemplate WITH (UPDLOCK, HOLDLOCK)
    WHERE TenantId = @TenantId AND Code = @Code;
    IF @Id IS NOT NULL AND @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52490, 'TEMPLATE_CHANGED|Someone else changed this template. Reload and try again.', 1;
    IF @Id IS NOT NULL AND (@OldSource <> @SourceType OR ISNULL(@OldForm, N'') <> ISNULL(@FormCode, N''))
        THROW 52491, 'SOURCE_LOCKED|A template''s data source cannot change. Duplicate it as a new template instead.', 1;

    IF @IsDefault = 1
        UPDATE Core.LabelTemplate SET IsDefault = 0
        WHERE TenantId = @TenantId AND SourceType = @SourceType AND ISNULL(FormCode, N'') = ISNULL(@FormCode, N'') AND Code <> @Code AND IsDefault = 1;

    DECLARE @Created BIT = 0, @Action VARCHAR(20) = 'Update';
    IF @Id IS NULL
    BEGIN
        INSERT INTO Core.LabelTemplate (TenantId, Code, Name, SourceType, FormCode, Unit, Width, Height, LayoutJson, DesignJson, IsDefault, IsActive, CreatedBy)
        VALUES (@TenantId, @Code, @Name, @SourceType, @FormCode, @Unit, @Width, @Height, @LayoutJson, @DesignJson, @IsDefault, @IsActive, @UserId);
        SET @Created = 1; SET @Action = 'Create'; SET @Old = NULL;
    END
    ELSE
        UPDATE Core.LabelTemplate
        SET Name = @Name, Unit = @Unit, Width = @Width, Height = @Height, LayoutJson = @LayoutJson, DesignJson = @DesignJson,
            IsDefault = @IsDefault, IsActive = @IsActive, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
        WHERE LabelTemplateId = @Id;

    DECLARE @New NVARCHAR(MAX) = (SELECT @Name AS name, @SourceType AS source, @FormCode AS form, @Unit AS unit, @Width AS width, @Height AS height,
               @IsDefault AS isDefault, @IsActive AS isActive
        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Platform', @EntityType = N'LabelTemplate', @EntityId = @Code, @Action = @Action,
         @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT @Created AS Created;
END;
GO
