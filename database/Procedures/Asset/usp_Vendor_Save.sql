/* Creates or updates a vendor by code. Returns Created. */
CREATE OR ALTER PROCEDURE Asset.usp_Vendor_Save
    @Code            NVARCHAR(50),
    @Name            NVARCHAR(200),
    @ContactName     NVARCHAR(200) = NULL,
    @Email           NVARCHAR(256) = NULL,
    @Phone           NVARCHAR(50) = NULL,
    @TaxNumber       NVARCHAR(50) = NULL,
    @Address         NVARCHAR(500) = NULL,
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
    SELECT @Id = VendorId, @RowVer = RowVer,
           @Old = (SELECT Name AS name, ContactName AS contactName, Email AS email, Phone AS phone, TaxNumber AS taxNumber, IsActive AS isActive FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES)
    FROM Asset.Vendor WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND Code = @Code;
    IF @Id IS NOT NULL AND @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52403, 'VENDOR_CHANGED|Someone else changed this vendor. Reload and try again.', 1;

    DECLARE @Created BIT = 0, @Action VARCHAR(20) = 'Update';
    IF @Id IS NULL
    BEGIN
        INSERT INTO Asset.Vendor (TenantId, Code, Name, ContactName, Email, Phone, TaxNumber, Address, IsActive, CreatedBy)
        VALUES (@TenantId, @Code, @Name, @ContactName, @Email, @Phone, @TaxNumber, @Address, @IsActive, @UserId);
        SET @Created = 1; SET @Action = 'Create'; SET @Old = NULL;
    END
    ELSE
        UPDATE Asset.Vendor
        SET Name = @Name, ContactName = @ContactName, Email = @Email, Phone = @Phone, TaxNumber = @TaxNumber, Address = @Address,
            IsActive = @IsActive, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
        WHERE VendorId = @Id;

    DECLARE @New NVARCHAR(MAX) = (SELECT @Name AS name, @ContactName AS contactName, @Email AS email, @Phone AS phone, @TaxNumber AS taxNumber, @IsActive AS isActive FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Asset', @EntityType = N'Vendor', @EntityId = @Code, @Action = @Action,
         @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT @Created AS Created;
END;
GO
