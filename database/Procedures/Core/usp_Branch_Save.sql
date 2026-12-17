/* Creates or updates a branch by code. Company and location are optional codes from their masters. Returns Created. */
CREATE OR ALTER PROCEDURE Core.usp_Branch_Save
    @Code              NVARCHAR(50),
    @Name              NVARCHAR(200),
    @OrganizationCode  NVARCHAR(50) = NULL,
    @LocationCode      NVARCHAR(50) = NULL,
    @ContactName       NVARCHAR(200) = NULL,
    @Email             NVARCHAR(256) = NULL,
    @Phone             NVARCHAR(50) = NULL,
    @AddressLine1      NVARCHAR(200) = NULL,
    @AddressLine2      NVARCHAR(200) = NULL,
    @City              NVARCHAR(100) = NULL,
    @State             NVARCHAR(100) = NULL,
    @PostalCode        NVARCHAR(20) = NULL,
    @Country           NVARCHAR(100) = NULL,
    @IsActive          BIT = 1,
    @ExpectedRowVer    BINARY(8) = NULL,
    @TenantId          INT,
    @UserId            BIGINT,
    @CorrelationId     VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @OrganizationId INT = NULL, @LocationId INT = NULL;
    IF @OrganizationCode IS NOT NULL
    BEGIN
        SELECT @OrganizationId = OrganizationId FROM Core.Organization WHERE TenantId = @TenantId AND Code = @OrganizationCode AND IsDeleted = 0;
        IF @OrganizationId IS NULL THROW 51470, 'UNKNOWN_ORGANIZATION|That company does not exist.', 1;
    END;
    IF @LocationCode IS NOT NULL
    BEGIN
        SELECT @LocationId = LocationId FROM Core.Location WHERE TenantId = @TenantId AND Code = @LocationCode AND IsDeleted = 0;
        IF @LocationId IS NULL THROW 51471, 'UNKNOWN_LOCATION|That location does not exist.', 1;
    END;

    BEGIN TRANSACTION;
    DECLARE @Id INT, @RowVer BINARY(8), @Old NVARCHAR(MAX);
    SELECT @Id = b.BranchId, @RowVer = b.RowVer,
           @Old = (SELECT b.Name AS name, o.Code AS company, l.Code AS location, b.ContactName AS contactName, b.Email AS email,
                          b.Phone AS phone, b.AddressLine1 AS addressLine1, b.AddressLine2 AS addressLine2, b.City AS city,
                          b.State AS state, b.PostalCode AS postalCode, b.Country AS country, b.IsActive AS isActive
                   FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES)
    FROM Core.Branch b WITH (UPDLOCK, HOLDLOCK)
    LEFT JOIN Core.Organization o ON o.OrganizationId = b.OrganizationId
    LEFT JOIN Core.Location l ON l.LocationId = b.LocationId
    WHERE b.TenantId = @TenantId AND b.Code = @Code;
    IF @Id IS NOT NULL AND @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52470, 'BRANCH_CHANGED|Someone else changed this branch. Reload and try again.', 1;

    DECLARE @Created BIT = 0, @Action VARCHAR(20) = 'Update';
    IF @Id IS NULL
    BEGIN
        INSERT INTO Core.Branch (TenantId, Code, Name, OrganizationId, LocationId, ContactName, Email, Phone, AddressLine1, AddressLine2,
                                 City, State, PostalCode, Country, IsActive, CreatedBy)
        VALUES (@TenantId, @Code, @Name, @OrganizationId, @LocationId, @ContactName, @Email, @Phone, @AddressLine1, @AddressLine2,
                @City, @State, @PostalCode, @Country, @IsActive, @UserId);
        SET @Created = 1; SET @Action = 'Create'; SET @Old = NULL;
    END
    ELSE
        UPDATE Core.Branch
        SET Name = @Name, OrganizationId = @OrganizationId, LocationId = @LocationId, ContactName = @ContactName, Email = @Email,
            Phone = @Phone, AddressLine1 = @AddressLine1, AddressLine2 = @AddressLine2, City = @City, State = @State,
            PostalCode = @PostalCode, Country = @Country, IsActive = @IsActive, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
        WHERE BranchId = @Id;

    DECLARE @New NVARCHAR(MAX) = (SELECT @Name AS name, @OrganizationCode AS company, @LocationCode AS location, @ContactName AS contactName,
               @Email AS email, @Phone AS phone, @AddressLine1 AS addressLine1, @AddressLine2 AS addressLine2, @City AS city,
               @State AS state, @PostalCode AS postalCode, @Country AS country, @IsActive AS isActive
        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Platform', @EntityType = N'Branch', @EntityId = @Code, @Action = @Action,
         @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT @Created AS Created;
END;
GO
