/*
  Step 1 of creating a customer organisation (SYSTEM organisation only): adds the tenant, suspended until
  Security.usp_Tenant_Provision sets up its first administrator on a connection bound to the new tenant.
  Returns the new TenantId.
*/
CREATE OR ALTER PROCEDURE Core.usp_Tenant_Create
    @Code            NVARCHAR(50),
    @Name            NVARCHAR(200),
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    SET XACT_ABORT ON;
    IF NOT EXISTS (SELECT 1 FROM Core.Tenant WHERE TenantId = @TenantId AND Code = N'SYSTEM')
        THROW 53150, 'SYSTEM_ONLY|Only the SYSTEM organisation can manage tenants.', 1;
    IF @Code IS NULL OR LEN(@Code) < 2 OR @Code LIKE N'%[^A-Z0-9_-]%' COLLATE Latin1_General_BIN
        THROW 50153, 'INVALID_TENANT_CODE|Tenant codes use 2 to 50 capital letters, digits, underscore or hyphen.', 1;
    IF EXISTS (SELECT 1 FROM Core.Tenant WHERE Code = @Code)
        THROW 52152, 'TENANT_CODE_TAKEN|A tenant with this code already exists.', 1;

    BEGIN TRANSACTION;
    INSERT INTO Core.Tenant (Code, Name, Status, TimeZoneId, DefaultCurrency, CreatedBy)
    VALUES (@Code, @Name, 2, N'India Standard Time', 'INR', @UserId);
    DECLARE @NewId INT = SCOPE_IDENTITY();
    -- A new organisation starts with every active product (and so every menu); the SYSTEM organisation can take some away.
    INSERT INTO Core.TenantProduct (TenantId, ProductId, CreatedBy) SELECT @NewId, ProductId, @UserId FROM Core.Product WHERE IsActive = 1;
    DECLARE @New NVARCHAR(MAX) = (SELECT @Code AS code, @Name AS name FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'System', @EntityType = N'Tenant', @EntityId = @Code, @Action = 'Create',
        @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;

    SELECT @NewId AS TenantId;
END;
GO
