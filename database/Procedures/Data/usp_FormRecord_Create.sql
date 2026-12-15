/*
  Creates a record. The API has already validated @DataJson against published version @FormVersionNo;
  the procedure confirms that version is still the published one, enforces unique fields, assigns the record number,
  maintains the search index, and writes history and audit in the same transaction.
*/
CREATE OR ALTER PROCEDURE Data.usp_FormRecord_Create
    @FormCode       NVARCHAR(30),
    @FormVersionNo  INT,
    @DataJson       NVARCHAR(MAX),
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF ISJSON(@DataJson) = 0
        THROW 50022, 'INVALID_DATA|The record data is not valid JSON.', 1;

    BEGIN TRANSACTION;

    -- Shared lock held to commit: a publish waits until in-flight saves finish.
    DECLARE @FormId INT, @Published INT;
    SELECT @FormId = FormId, @Published = PublishedVersionNo
    FROM Configuration.Form WITH (HOLDLOCK)
    WHERE TenantId = @TenantId AND Code = @FormCode;
    IF @FormId IS NULL
        THROW 51021, 'FORM_NOT_FOUND|The form was not found.', 1;
    IF @Published IS NULL
        THROW 52023, 'FORM_NOT_PUBLISHED|The form has not been published yet.', 1;
    IF @Published <> @FormVersionNo
        THROW 52024, 'FORM_VERSION_CHANGED|The form was republished. Reload it and try again.', 1;

    DECLARE @VersionId INT = (SELECT FormVersionId FROM Configuration.FormVersion WHERE FormId = @FormId AND VersionNo = @Published);

    DECLARE @Index TABLE (FieldCode NVARCHAR(50) PRIMARY KEY, Label NVARCHAR(200), ValueText NVARCHAR(400), IsUnique BIT);
    INSERT INTO @Index (FieldCode, Label, ValueText, IsUnique)
    SELECT f.Code, f.Label, LEFT(LTRIM(RTRIM(JSON_VALUE(@DataJson, N'$."' + f.Code + N'"'))), 400), f.IsUnique
    FROM Configuration.FormField AS f
    WHERE f.FormVersionId = @VersionId AND (f.IsUnique = 1 OR f.IsSearchable = 1);
    DELETE FROM @Index WHERE ValueText IS NULL OR ValueText = N'';

    DECLARE @Duplicate NVARCHAR(200) =
        (SELECT TOP (1) i.Label
         FROM @Index AS i
         JOIN Data.FormRecordIndex AS x WITH (UPDLOCK, HOLDLOCK)
           ON x.TenantId = @TenantId AND x.FormId = @FormId AND x.FieldCode = i.FieldCode AND x.ValueText = i.ValueText AND x.IsUnique = 1
         WHERE i.IsUnique = 1);
    IF @Duplicate IS NOT NULL
    BEGIN
        DECLARE @Message NVARCHAR(2048) = N'DUPLICATE_VALUE|Another record already has this ' + @Duplicate + N'.';
        THROW 52025, @Message, 1;
    END;

    DECLARE @Number TABLE (FormattedNumber NVARCHAR(100), SequenceValue BIGINT);
    DECLARE @SequenceKey NVARCHAR(50) = N'FORM_' + @FormCode;
    INSERT INTO @Number EXEC Core.usp_NumberSequence_Next @SequenceKey = @SequenceKey, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    DECLARE @RecordNo NVARCHAR(60) = (SELECT TOP (1) FormattedNumber FROM @Number);

    INSERT INTO Data.FormRecord (TenantId, FormId, FormVersionNo, RecordNo, DataJson, CreatedBy)
    VALUES (@TenantId, @FormId, @Published, @RecordNo, @DataJson, @UserId);
    DECLARE @RecordId BIGINT = SCOPE_IDENTITY();
    DECLARE @PublicId UNIQUEIDENTIFIER = (SELECT PublicId FROM Data.FormRecord WHERE RecordId = @RecordId);

    INSERT INTO Data.FormRecordIndex (TenantId, RecordId, FormId, FieldCode, ValueText, IsUnique)
    SELECT @TenantId, @RecordId, @FormId, FieldCode, ValueText, IsUnique FROM @Index;

    INSERT INTO Data.FormRecordHistory (TenantId, RecordId, ChangeType, FormVersionNo, NewDataJson, ChangedBy, CorrelationId)
    VALUES (@TenantId, @RecordId, 'Create', @Published, @DataJson, @UserId, @CorrelationId);

    DECLARE @EntityType NVARCHAR(100) = N'Form.' + @FormCode;
    DECLARE @EntityId NVARCHAR(64) = CONVERT(NVARCHAR(36), @PublicId);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Forms', @EntityType = @EntityType, @EntityId = @EntityId, @Action = 'Create',
        @NewValues = @DataJson, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;

    COMMIT;

    EXEC Data.usp_FormRecord_Get @FormCode = @FormCode, @RecordId = @PublicId, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
END;
GO
