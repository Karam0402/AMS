/* Creates or updates a tax group by code. Returns Created. */
CREATE OR ALTER PROCEDURE Core.usp_TaxGroup_Save
    @Code            NVARCHAR(50),
    @Name            NVARCHAR(200),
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

    BEGIN TRANSACTION;
    DECLARE @Id INT, @RowVer BINARY(8), @Old NVARCHAR(MAX);
    SELECT @Id = TaxGroupId, @RowVer = RowVer,
           @Old = (SELECT Name AS name, IsActive AS isActive FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES)
    FROM Core.TaxGroup WITH (UPDLOCK, HOLDLOCK)
    WHERE TenantId = @TenantId AND Code = @Code;
    IF @Id IS NOT NULL AND @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52480, 'TAX_GROUP_CHANGED|Someone else changed this tax group. Reload and try again.', 1;

    DECLARE @Created BIT = 0, @Action VARCHAR(20) = 'Update';
    IF @Id IS NULL
    BEGIN
        INSERT INTO Core.TaxGroup (TenantId, Code, Name, IsActive, CreatedBy)
        VALUES (@TenantId, @Code, @Name, @IsActive, @UserId);
        SET @Created = 1; SET @Action = 'Create'; SET @Old = NULL;
    END
    ELSE
        UPDATE Core.TaxGroup
        SET Name = @Name, IsActive = @IsActive, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
        WHERE TaxGroupId = @Id;

    DECLARE @New NVARCHAR(MAX) = (SELECT @Name AS name, @IsActive AS isActive FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Platform', @EntityType = N'TaxGroup', @EntityId = @Code, @Action = @Action,
         @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT @Created AS Created;
END;
GO
