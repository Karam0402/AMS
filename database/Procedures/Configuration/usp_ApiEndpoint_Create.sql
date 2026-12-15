/* Creates an endpoint with its first draft. */
CREATE OR ALTER PROCEDURE Configuration.usp_ApiEndpoint_Create
    @EndpointCode    NVARCHAR(50),
    @Name            NVARCHAR(200),
    @Description     NVARCHAR(1000) = NULL,
    @DefinitionJson  NVARCHAR(MAX),
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF ISJSON(@DefinitionJson) = 0
        THROW 50030, 'INVALID_DEFINITION|The endpoint definition is not valid JSON.', 1;

    BEGIN TRANSACTION;

    IF EXISTS (SELECT 1 FROM Configuration.ApiEndpoint WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND Code = @EndpointCode)
        THROW 52030, 'ENDPOINT_CODE_TAKEN|An endpoint with this code already exists.', 1;

    INSERT INTO Configuration.ApiEndpoint (TenantId, Code, Name, Description, CreatedBy)
    VALUES (@TenantId, @EndpointCode, @Name, @Description, @UserId);
    DECLARE @Id INT = SCOPE_IDENTITY();

    INSERT INTO Configuration.ApiEndpointVersion (TenantId, ApiEndpointId, VersionNo, Status, DefinitionJson, CreatedBy)
    VALUES (@TenantId, @Id, 1, 1, @DefinitionJson, @UserId);

    DECLARE @New NVARCHAR(MAX) = (SELECT @EndpointCode AS code, @Name AS name, @Description AS description, JSON_QUERY(@DefinitionJson) AS definition FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Configuration', @EntityType = N'ApiEndpoint', @EntityId = @EndpointCode, @Action = 'Create',
        @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;

    COMMIT;
END;
GO
