/* Creates or updates a tax rate by code. The rate is a percentage from 0 to 100 and belongs to one tax group. Returns Created. */
CREATE OR ALTER PROCEDURE Core.usp_TaxRate_Save
    @Code            NVARCHAR(50),
    @Name            NVARCHAR(200),
    @RatePercent     DECIMAL(7,3),
    @TaxGroupCode    NVARCHAR(50),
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
    IF @RatePercent IS NULL OR @RatePercent < 0 OR @RatePercent > 100
        THROW 50480, 'INVALID_TAX_RATE|The tax rate must be a percentage from 0 to 100.', 1;

    DECLARE @GroupId INT;
    SELECT @GroupId = TaxGroupId FROM Core.TaxGroup WHERE TenantId = @TenantId AND Code = @TaxGroupCode;
    IF @GroupId IS NULL THROW 51480, 'UNKNOWN_TAX_GROUP|That tax group does not exist.', 1;

    BEGIN TRANSACTION;
    DECLARE @Id INT, @RowVer BINARY(8), @Old NVARCHAR(MAX);
    SELECT @Id = r.TaxRateId, @RowVer = r.RowVer,
           @Old = (SELECT r.Name AS name, r.RatePercent AS ratePercent, g.Code AS taxGroup, r.IsActive AS isActive
                   FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES)
    FROM Core.TaxRate r WITH (UPDLOCK, HOLDLOCK)
    JOIN Core.TaxGroup g ON g.TaxGroupId = r.TaxGroupId
    WHERE r.TenantId = @TenantId AND r.Code = @Code;
    IF @Id IS NOT NULL AND @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52481, 'TAX_RATE_CHANGED|Someone else changed this tax rate. Reload and try again.', 1;

    DECLARE @Created BIT = 0, @Action VARCHAR(20) = 'Update';
    IF @Id IS NULL
    BEGIN
        INSERT INTO Core.TaxRate (TenantId, Code, Name, RatePercent, TaxGroupId, IsActive, CreatedBy)
        VALUES (@TenantId, @Code, @Name, @RatePercent, @GroupId, @IsActive, @UserId);
        SET @Created = 1; SET @Action = 'Create'; SET @Old = NULL;
    END
    ELSE
        UPDATE Core.TaxRate
        SET Name = @Name, RatePercent = @RatePercent, TaxGroupId = @GroupId, IsActive = @IsActive,
            ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
        WHERE TaxRateId = @Id;

    DECLARE @New NVARCHAR(MAX) = (SELECT @Name AS name, @RatePercent AS ratePercent, @TaxGroupCode AS taxGroup, @IsActive AS isActive
        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Platform', @EntityType = N'TaxRate', @EntityId = @Code, @Action = @Action,
         @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT @Created AS Created;
END;
GO
