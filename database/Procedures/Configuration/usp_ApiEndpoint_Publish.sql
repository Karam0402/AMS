/*
  Publishes the endpoint's draft after the API has validated it (the row version pins the validated draft).
  Creates the endpoint's permission Dyn.{code}.Execute on first publish and writes the audit entry.
*/
CREATE OR ALTER PROCEDURE Configuration.usp_ApiEndpoint_Publish
    @EndpointCode    NVARCHAR(50),
    @ExpectedRowVer  BINARY(8),
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    BEGIN TRANSACTION;

    DECLARE @Id INT, @OldVersionNo INT;
    SELECT @Id = ApiEndpointId, @OldVersionNo = PublishedVersionNo
    FROM Configuration.ApiEndpoint WITH (UPDLOCK, HOLDLOCK)
    WHERE TenantId = @TenantId AND Code = @EndpointCode;
    IF @Id IS NULL
        THROW 51030, 'ENDPOINT_NOT_FOUND|The endpoint was not found.', 1;

    DECLARE @DraftId INT, @DraftNo INT, @DraftRowVer BINARY(8), @Definition NVARCHAR(MAX);
    SELECT @DraftId = ApiEndpointVersionId, @DraftNo = VersionNo, @DraftRowVer = RowVer, @Definition = DefinitionJson
    FROM Configuration.ApiEndpointVersion WHERE ApiEndpointId = @Id AND Status = 1;
    IF @DraftId IS NULL
        THROW 52032, 'NO_DRAFT|There is no draft to publish.', 1;
    IF @ExpectedRowVer IS NULL OR @ExpectedRowVer <> @DraftRowVer
        THROW 52031, 'DRAFT_CHANGED|Someone else changed this draft. Reload it and try again.', 1;

    UPDATE Configuration.ApiEndpointVersion SET Status = 3, ModifiedBy = @UserId, ModifiedAt = @Now WHERE ApiEndpointId = @Id AND Status = 2;
    UPDATE Configuration.ApiEndpointVersion SET Status = 2, PublishedBy = @UserId, PublishedAt = @Now WHERE ApiEndpointVersionId = @DraftId;
    UPDATE Configuration.ApiEndpoint SET PublishedVersionNo = @DraftNo, ModifiedBy = @UserId, ModifiedAt = @Now WHERE ApiEndpointId = @Id;

    DECLARE @Permission NVARCHAR(150) = N'Dyn.' + @EndpointCode + N'.Execute';
    IF NOT EXISTS (SELECT 1 FROM Security.Permission WHERE Code = @Permission)
        INSERT INTO Security.Permission (Code, Module, Description) VALUES (@Permission, N'Dynamic API', N'Call dynamic endpoint ' + @EndpointCode);

    DECLARE @Old NVARCHAR(MAX) = (SELECT @OldVersionNo AS publishedVersion FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    DECLARE @New NVARCHAR(MAX) = (SELECT @DraftNo AS publishedVersion, JSON_QUERY(@Definition) AS definition FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Configuration', @EntityType = N'ApiEndpoint', @EntityId = @EndpointCode, @Action = 'StatusChange',
        @ChangedFields = N'["publishedVersion"]', @OldValues = @Old, @NewValues = @New,
        @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;

    COMMIT;

    SELECT @DraftNo AS VersionNo, @Now AS PublishedAt;
END;
GO
