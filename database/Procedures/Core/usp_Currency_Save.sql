/*
  Adds or changes a currency (name, symbol, decimals, order, active). SYSTEM organisation only. A currency that an
  organisation uses as its default cannot be switched off. Returns Created.
*/
CREATE OR ALTER PROCEDURE Core.usp_Currency_Save
    @Code            CHAR(3),
    @Name            NVARCHAR(100),
    @Symbol          NVARCHAR(10),
    @DecimalPlaces   TINYINT = 2,
    @SortOrder       INT = 1000,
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
    IF NOT EXISTS (SELECT 1 FROM Core.Tenant WHERE TenantId = @TenantId AND Code = N'SYSTEM')
        THROW 53951, 'SYSTEM_ONLY|Only the SYSTEM organisation can change the currencies.', 1;
    IF @Code IS NULL OR @Code NOT LIKE '[A-Z][A-Z][A-Z]'
        THROW 50960, 'INVALID_CURRENCY|A currency code is three capital letters, such as INR.', 1;
    IF @IsActive = 0 AND EXISTS (SELECT 1 FROM Core.TenantSetting WHERE RTRIM(CurrencyCode) = @Code)
        THROW 50961, 'CURRENCY_IN_USE|An organisation uses this currency as its default, so it cannot be switched off.', 1;

    BEGIN TRANSACTION;
    DECLARE @RowVer BINARY(8), @Exists BIT = 0, @Old NVARCHAR(MAX);
    SELECT @Exists = 1, @RowVer = RowVer,
           @Old = (SELECT Name AS name, Symbol AS symbol, DecimalPlaces AS decimalPlaces, SortOrder AS sortOrder, IsActive AS isActive
                   FOR JSON PATH, WITHOUT_ARRAY_WRAPPER)
    FROM Core.Currency WITH (UPDLOCK, HOLDLOCK) WHERE CurrencyCode = @Code;
    IF @Exists = 1 AND @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52960, 'CURRENCY_CHANGED|Someone else changed this currency. Reload and try again.', 1;

    IF @Exists = 1
        UPDATE Core.Currency
        SET Name = @Name, Symbol = @Symbol, DecimalPlaces = @DecimalPlaces, SortOrder = @SortOrder, IsActive = @IsActive,
            ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
        WHERE CurrencyCode = @Code;
    ELSE
        INSERT INTO Core.Currency (CurrencyCode, Name, Symbol, DecimalPlaces, SortOrder, IsActive, CreatedBy)
        VALUES (@Code, @Name, @Symbol, @DecimalPlaces, @SortOrder, @IsActive, @UserId);

    DECLARE @New NVARCHAR(MAX) = (SELECT @Name AS name, @Symbol AS symbol, @DecimalPlaces AS decimalPlaces, @SortOrder AS sortOrder, @IsActive AS isActive
                                  FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    DECLARE @Action VARCHAR(20) = CASE WHEN @Exists = 1 THEN 'Update' ELSE 'Create' END;
    DECLARE @Id NVARCHAR(64) = CAST(@Code AS NVARCHAR(64));
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'System', @EntityType = N'Currency', @EntityId = @Id, @Action = @Action,
         @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT CAST(CASE WHEN @Exists = 1 THEN 0 ELSE 1 END AS BIT) AS Created;
END;
GO
