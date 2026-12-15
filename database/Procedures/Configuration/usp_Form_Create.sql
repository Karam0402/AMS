/* Creates a form with an empty or supplied draft (version 1). */
CREATE OR ALTER PROCEDURE Configuration.usp_Form_Create
    @FormCode        NVARCHAR(30),
    @Name            NVARCHAR(200),
    @Description     NVARCHAR(1000) = NULL,
    @Module          NVARCHAR(50) = N'General',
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
        THROW 50020, 'INVALID_DEFINITION|The form definition is not valid JSON.', 1;

    BEGIN TRANSACTION;

    IF EXISTS (SELECT 1 FROM Configuration.Form WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND Code = @FormCode)
        THROW 52020, 'FORM_CODE_TAKEN|A form with this code already exists.', 1;

    INSERT INTO Configuration.Form (TenantId, Code, Name, Description, Module, CreatedBy)
    VALUES (@TenantId, @FormCode, @Name, @Description, @Module, @UserId);
    DECLARE @FormId INT = SCOPE_IDENTITY();

    INSERT INTO Configuration.FormVersion (TenantId, FormId, VersionNo, Status, DefinitionJson, CreatedBy)
    VALUES (@TenantId, @FormId, 1, 1, @DefinitionJson, @UserId);

    DECLARE @New NVARCHAR(MAX) = (SELECT @FormCode AS code, @Name AS name, @Description AS description, @Module AS module FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Configuration', @EntityType = N'Form', @EntityId = @FormCode, @Action = 'Create',
        @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;

    COMMIT;
END;
GO
