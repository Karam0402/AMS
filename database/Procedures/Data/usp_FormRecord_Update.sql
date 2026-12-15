/*
  Replaces a record's data. @ExpectedRowVer is the row version the user loaded; a mismatch means someone else saved first.
  The record moves to the current published version, which the API validated the data against.
*/
CREATE OR ALTER PROCEDURE Data.usp_FormRecord_Update
    @FormCode        NVARCHAR(30),
    @RecordId        UNIQUEIDENTIFIER,
    @FormVersionNo   INT,
    @DataJson        NVARCHAR(MAX),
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
    IF ISJSON(@DataJson) = 0
        THROW 50022, 'INVALID_DATA|The record data is not valid JSON.', 1;

    BEGIN TRANSACTION;

    DECLARE @FormId INT, @Published INT;
    SELECT @FormId = FormId, @Published = PublishedVersionNo
    FROM Configuration.Form WITH (HOLDLOCK)
    WHERE TenantId = @TenantId AND Code = @FormCode;
    IF @FormId IS NULL
        THROW 51021, 'FORM_NOT_FOUND|The form was not found.', 1;

    DECLARE @Id BIGINT, @RowVer BINARY(8), @OldData NVARCHAR(MAX);
    SELECT @Id = RecordId, @RowVer = RowVer, @OldData = DataJson
    FROM Data.FormRecord WITH (UPDLOCK, HOLDLOCK)
    WHERE TenantId = @TenantId AND FormId = @FormId AND PublicId = @RecordId AND IsDeleted = 0;
    IF @Id IS NULL
        THROW 51022, 'RECORD_NOT_FOUND|The record was not found.', 1;
    IF @ExpectedRowVer IS NULL OR @ExpectedRowVer <> @RowVer
        THROW 52026, 'RECORD_CHANGED|Someone else changed this record. Reload it and try again.', 1;
    IF @Published IS NULL OR @Published <> @FormVersionNo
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
         WHERE i.IsUnique = 1 AND x.RecordId <> @Id);
    IF @Duplicate IS NOT NULL
    BEGIN
        DECLARE @Message NVARCHAR(2048) = N'DUPLICATE_VALUE|Another record already has this ' + @Duplicate + N'.';
        THROW 52025, @Message, 1;
    END;

    UPDATE Data.FormRecord
    SET DataJson = @DataJson, FormVersionNo = @Published, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
    WHERE RecordId = @Id;

    DELETE FROM Data.FormRecordIndex WHERE RecordId = @Id;
    INSERT INTO Data.FormRecordIndex (TenantId, RecordId, FormId, FieldCode, ValueText, IsUnique)
    SELECT @TenantId, @Id, @FormId, FieldCode, ValueText, IsUnique FROM @Index;

    INSERT INTO Data.FormRecordHistory (TenantId, RecordId, ChangeType, FormVersionNo, OldDataJson, NewDataJson, ChangedBy, CorrelationId)
    VALUES (@TenantId, @Id, 'Update', @Published, @OldData, @DataJson, @UserId, @CorrelationId);

    DECLARE @EntityType NVARCHAR(100) = N'Form.' + @FormCode;
    DECLARE @EntityId NVARCHAR(64) = CONVERT(NVARCHAR(36), @RecordId);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Forms', @EntityType = @EntityType, @EntityId = @EntityId, @Action = 'Update',
        @OldValues = @OldData, @NewValues = @DataJson, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;

    COMMIT;

    EXEC Data.usp_FormRecord_Get @FormCode = @FormCode, @RecordId = @RecordId, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
END;
GO
