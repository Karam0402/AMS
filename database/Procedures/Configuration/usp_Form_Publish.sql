/*
  Publishes the form's draft. The API validates the draft first and passes the row version it validated,
  so a draft changed in between is never published unchecked.
  Freezes the draft, retires the previous published version, copies sections and fields into relational tables,
  creates the form's record permissions and number sequence on first publish, and writes the audit entry.
*/
CREATE OR ALTER PROCEDURE Configuration.usp_Form_Publish
    @FormCode        NVARCHAR(30),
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

    DECLARE @FormId INT, @OldVersionNo INT;
    SELECT @FormId = FormId, @OldVersionNo = PublishedVersionNo
    FROM Configuration.Form WITH (UPDLOCK, HOLDLOCK)
    WHERE TenantId = @TenantId AND Code = @FormCode;
    IF @FormId IS NULL
        THROW 51020, 'FORM_NOT_FOUND|The form was not found.', 1;

    DECLARE @DraftId INT, @DraftNo INT, @DraftRowVer BINARY(8), @Definition NVARCHAR(MAX);
    SELECT @DraftId = FormVersionId, @DraftNo = VersionNo, @DraftRowVer = RowVer, @Definition = DefinitionJson
    FROM Configuration.FormVersion WHERE FormId = @FormId AND Status = 1;
    IF @DraftId IS NULL
        THROW 52022, 'NO_DRAFT|There is no draft to publish.', 1;
    IF @ExpectedRowVer IS NULL OR @ExpectedRowVer <> @DraftRowVer
        THROW 52021, 'DRAFT_CHANGED|Someone else changed this draft. Reload it and try again.', 1;

    UPDATE Configuration.FormVersion SET Status = 3, ModifiedBy = @UserId, ModifiedAt = @Now
    WHERE FormId = @FormId AND Status = 2;

    UPDATE Configuration.FormVersion
    SET Status = 2, PublishedBy = @UserId, PublishedAt = @Now,
        Checksum = HASHBYTES('SHA2_256', DefinitionJson)
    WHERE FormVersionId = @DraftId;

    INSERT INTO Configuration.FormSection (TenantId, FormVersionId, Code, Title, Columns, SortOrder)
    SELECT @TenantId, @DraftId, s.code, s.title, ISNULL(s.columns, 1), ISNULL(s.sortOrder, 0)
    FROM OPENJSON(@Definition, '$.sections')
         WITH (code NVARCHAR(50) '$.code', title NVARCHAR(200) '$.title', columns TINYINT '$.columns', sortOrder INT '$.sortOrder') AS s;

    INSERT INTO Configuration.FormField (TenantId, FormVersionId, Code, Label, FieldTypeCode, SectionCode, SortOrder,
                                         IsRequired, IsUnique, IsSearchable, IsHidden, LookupListCode)
    SELECT @TenantId, @DraftId, f.code, f.label, f.type, f.section, ISNULL(f.sortOrder, 0),
           ISNULL(f.required, 0), ISNULL(f.isUnique, 0), ISNULL(f.searchable, 0), ISNULL(f.hidden, 0), f.lookupList
    FROM OPENJSON(@Definition, '$.fields')
         WITH (code NVARCHAR(50) '$.code', label NVARCHAR(200) '$.label', type VARCHAR(20) '$.type', section NVARCHAR(50) '$.section',
               sortOrder INT '$.sortOrder', required BIT '$.required', isUnique BIT '$.unique', searchable BIT '$.searchable',
               hidden BIT '$.hidden', lookupList NVARCHAR(50) '$.lookupList') AS f;

    UPDATE Configuration.Form SET PublishedVersionNo = @DraftNo, ModifiedBy = @UserId, ModifiedAt = @Now WHERE FormId = @FormId;

    -- Record permissions for this form. The catalogue is global; roles grant them per tenant.
    MERGE Security.Permission AS target
    USING (VALUES (N'View', N'View records'), (N'Create', N'Create records'), (N'Edit', N'Edit records'), (N'Delete', N'Delete records'))
          AS source (Action, Description)
    ON target.Code = N'Form.' + @FormCode + N'.' + source.Action
    WHEN NOT MATCHED THEN INSERT (Code, Module, Description)
        VALUES (N'Form.' + @FormCode + N'.' + source.Action, N'Forms', source.Description + N' of form ' + @FormCode);

    IF NOT EXISTS (SELECT 1 FROM Core.NumberSequence WHERE TenantId = @TenantId AND SequenceKey = N'FORM_' + @FormCode)
        INSERT INTO Core.NumberSequence (TenantId, SequenceKey, Pattern, Padding)
        VALUES (@TenantId, N'FORM_' + @FormCode, @FormCode + N'-{N}', 5);

    DECLARE @Old NVARCHAR(MAX) = (SELECT @OldVersionNo AS publishedVersion FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    DECLARE @New NVARCHAR(MAX) = (SELECT @DraftNo AS publishedVersion FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Configuration', @EntityType = N'Form', @EntityId = @FormCode, @Action = 'StatusChange',
        @ChangedFields = N'["publishedVersion"]', @OldValues = @Old, @NewValues = @New,
        @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;

    COMMIT;

    SELECT @DraftNo AS VersionNo, @Now AS PublishedAt;
END;
GO
