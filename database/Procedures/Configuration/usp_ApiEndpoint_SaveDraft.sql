/* Saves the endpoint's draft, starting a new draft version after a publish. Returns the draft's version number and row version. */
CREATE OR ALTER PROCEDURE Configuration.usp_ApiEndpoint_SaveDraft
    @EndpointCode    NVARCHAR(50),
    @Name            NVARCHAR(200),
    @Description     NVARCHAR(1000) = NULL,
    @IsActive        BIT = 1,
    @DefinitionJson  NVARCHAR(MAX),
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
    IF ISJSON(@DefinitionJson) = 0
        THROW 50030, 'INVALID_DEFINITION|The endpoint definition is not valid JSON.', 1;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    BEGIN TRANSACTION;

    DECLARE @Id INT = (SELECT ApiEndpointId FROM Configuration.ApiEndpoint WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND Code = @EndpointCode);
    IF @Id IS NULL
        THROW 51030, 'ENDPOINT_NOT_FOUND|The endpoint was not found.', 1;

    DECLARE @DraftId INT, @DraftRowVer BINARY(8);
    SELECT @DraftId = ApiEndpointVersionId, @DraftRowVer = RowVer FROM Configuration.ApiEndpointVersion WHERE ApiEndpointId = @Id AND Status = 1;

    IF @DraftId IS NULL
    BEGIN
        INSERT INTO Configuration.ApiEndpointVersion (TenantId, ApiEndpointId, VersionNo, Status, DefinitionJson, CreatedBy)
        SELECT @TenantId, @Id, ISNULL(MAX(VersionNo), 0) + 1, 1, @DefinitionJson, @UserId
        FROM Configuration.ApiEndpointVersion WHERE ApiEndpointId = @Id;
        SET @DraftId = SCOPE_IDENTITY();
    END
    ELSE
    BEGIN
        IF @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @DraftRowVer
            THROW 52031, 'DRAFT_CHANGED|Someone else changed this draft. Reload it and try again.', 1;

        UPDATE Configuration.ApiEndpointVersion
        SET DefinitionJson = @DefinitionJson, ModifiedBy = @UserId, ModifiedAt = @Now
        WHERE ApiEndpointVersionId = @DraftId;
    END;

    -- Name, description and on/off apply immediately; the definition applies when published.
    UPDATE Configuration.ApiEndpoint
    SET Name = @Name, Description = @Description, IsActive = @IsActive, ModifiedBy = @UserId, ModifiedAt = @Now
    WHERE ApiEndpointId = @Id;

    COMMIT;

    SELECT VersionNo, RowVer FROM Configuration.ApiEndpointVersion WHERE ApiEndpointVersionId = @DraftId;
END;
GO
