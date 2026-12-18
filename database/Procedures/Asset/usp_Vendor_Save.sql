/* Creates or updates a vendor (Core.Vendor) by code. @LocationCode: an optional location from the location master. Returns Created. */
CREATE OR ALTER PROCEDURE Asset.usp_Vendor_Save
    @Code                   NVARCHAR(50),
    @Name                   NVARCHAR(200),
    @ContactName            NVARCHAR(200) = NULL,
    @Email                  NVARCHAR(256) = NULL,
    @Phone                  NVARCHAR(50) = NULL,
    @TaxNumber              NVARCHAR(50) = NULL,
    @RegistrationNo2        NVARCHAR(50) = NULL,
    @RegistrationNo3        NVARCHAR(50) = NULL,
    @AddressLine1           NVARCHAR(200) = NULL,
    @AddressLine2           NVARCHAR(200) = NULL,
    @City                   NVARCHAR(100) = NULL,
    @State                  NVARCHAR(100) = NULL,
    @PostalCode             NVARCHAR(20) = NULL,
    @Country                NVARCHAR(100) = NULL,
    @Rating                 TINYINT = NULL,
    @IsCustomer             BIT = 0,
    @ShowInTicketReportedBy BIT = 0,
    @CreateUser             BIT = 0,
    @Amount                 DECIMAL(18, 2) = NULL,
    @LocationCode           NVARCHAR(50) = NULL,
    @Notes                  NVARCHAR(2000) = NULL,
    @IsActive               BIT = 1,
    @ExpectedRowVer         BINARY(8) = NULL,
    @TenantId               INT,
    @UserId                 BIGINT,
    @CorrelationId          VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @Rating IS NOT NULL AND @Rating NOT BETWEEN 1 AND 5
        THROW 50460, 'INVALID_RATING|Vendor rating must be between 1 and 5.', 1;
    IF @Amount IS NOT NULL AND @Amount < 0
        THROW 50461, 'INVALID_AMOUNT|Vendor amount cannot be negative.', 1;

    DECLARE @LocationId INT = NULL;
    IF @LocationCode IS NOT NULL
    BEGIN
        SELECT @LocationId = LocationId FROM Core.Location WHERE TenantId = @TenantId AND Code = @LocationCode AND IsDeleted = 0;
        IF @LocationId IS NULL THROW 51460, 'UNKNOWN_LOCATION|That location does not exist.', 1;
    END;

    BEGIN TRANSACTION;
    DECLARE @Id INT, @RowVer BINARY(8), @Old NVARCHAR(MAX);
    SELECT @Id = v.VendorId, @RowVer = v.RowVer,
           @Old = (SELECT v.Name AS name, v.ContactName AS contactName, v.Email AS email, v.Phone AS phone,
                          v.TaxNumber AS registrationNo1, v.RegistrationNo2 AS registrationNo2, v.RegistrationNo3 AS registrationNo3,
                          v.AddressLine1 AS addressLine1, v.AddressLine2 AS addressLine2, v.City AS city, v.State AS state,
                          v.PostalCode AS postalCode, v.Country AS country, v.Rating AS rating, v.IsCustomer AS isCustomer,
                          v.ShowInTicketReportedBy AS showInTicketReportedBy, v.CreateUser AS createUser, v.Amount AS amount,
                          l.Code AS location, v.Notes AS notes, v.IsActive AS isActive
                   FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES)
    FROM Core.Vendor v WITH (UPDLOCK, HOLDLOCK)
    LEFT JOIN Core.Location l ON l.LocationId = v.LocationId
    WHERE v.TenantId = @TenantId AND v.Code = @Code;
    IF @Id IS NOT NULL AND @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52403, 'VENDOR_CHANGED|Someone else changed this vendor. Reload and try again.', 1;

    DECLARE @Created BIT = 0, @Action VARCHAR(20) = 'Update';
    IF @Id IS NULL
    BEGIN
        INSERT INTO Core.Vendor (TenantId, Code, Name, ContactName, Email, Phone, TaxNumber, RegistrationNo2, RegistrationNo3,
                                 AddressLine1, AddressLine2, City, State, PostalCode, Country, Rating, IsCustomer,
                                 ShowInTicketReportedBy, CreateUser, Amount, LocationId, Notes, IsActive, CreatedBy)
        VALUES (@TenantId, @Code, @Name, @ContactName, @Email, @Phone, @TaxNumber, @RegistrationNo2, @RegistrationNo3,
                @AddressLine1, @AddressLine2, @City, @State, @PostalCode, @Country, @Rating, @IsCustomer,
                @ShowInTicketReportedBy, @CreateUser, @Amount, @LocationId, @Notes, @IsActive, @UserId);
        SET @Created = 1; SET @Action = 'Create'; SET @Old = NULL;
    END
    ELSE
        UPDATE Core.Vendor
        SET Name = @Name, ContactName = @ContactName, Email = @Email, Phone = @Phone, TaxNumber = @TaxNumber,
            RegistrationNo2 = @RegistrationNo2, RegistrationNo3 = @RegistrationNo3, AddressLine1 = @AddressLine1,
            AddressLine2 = @AddressLine2, City = @City, State = @State, PostalCode = @PostalCode, Country = @Country,
            Rating = @Rating, IsCustomer = @IsCustomer, ShowInTicketReportedBy = @ShowInTicketReportedBy, CreateUser = @CreateUser,
            Amount = @Amount, LocationId = @LocationId, Notes = @Notes, IsActive = @IsActive,
            ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
        WHERE VendorId = @Id;

    DECLARE @New NVARCHAR(MAX) = (SELECT @Name AS name, @ContactName AS contactName, @Email AS email, @Phone AS phone,
               @TaxNumber AS registrationNo1, @RegistrationNo2 AS registrationNo2, @RegistrationNo3 AS registrationNo3,
               @AddressLine1 AS addressLine1, @AddressLine2 AS addressLine2, @City AS city, @State AS state,
               @PostalCode AS postalCode, @Country AS country, @Rating AS rating, @IsCustomer AS isCustomer,
               @ShowInTicketReportedBy AS showInTicketReportedBy, @CreateUser AS createUser, @Amount AS amount,
               @LocationCode AS location, @Notes AS notes, @IsActive AS isActive
        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Asset', @EntityType = N'Vendor', @EntityId = @Code, @Action = @Action,
         @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT @Created AS Created;
END;
GO
