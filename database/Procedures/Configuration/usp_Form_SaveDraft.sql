/*
  Saves the form's draft. If the form has no draft (it was just published), a new draft version is started.
  @ExpectedRowVer guards against overwriting someone else's draft changes (NULL skips the check).
  Returns the draft's version number and new row version.
*/
CREATE OR ALTER PROCEDURE Configuration.usp_Form_SaveDraft
    @FormCode        NVARCHAR(30),
    @Name            NVARCHAR(200),
    @Description     NVARCHAR(1000) = NULL,
    @Module          NVARCHAR(50) = N'General',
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
        THROW 50020, 'INVALID_DEFINITION|The form definition is not valid JSON.', 1;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    BEGIN TRANSACTION;

    DECLARE @FormId INT = (SELECT FormId FROM Configuration.Form WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND Code = @FormCode);
    IF @FormId IS NULL
        THROW 51020, 'FORM_NOT_FOUND|The form was not found.', 1;

    DECLARE @DraftId INT, @DraftRowVer BINARY(8);
    SELECT @DraftId = FormVersionId, @DraftRowVer = RowVer FROM Configuration.FormVersion WHERE FormId = @FormId AND Status = 1;

    IF @DraftId IS NULL
    BEGIN
        INSERT INTO Configuration.FormVersion (TenantId, FormId, VersionNo, Status, DefinitionJson, CreatedBy)
        SELECT @TenantId, @FormId, ISNULL(MAX(VersionNo), 0) + 1, 1, @DefinitionJson, @UserId
        FROM Configuration.FormVersion WHERE FormId = @FormId;
        SET @DraftId = SCOPE_IDENTITY();
    END
    ELSE
    BEGIN
        IF @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @DraftRowVer
            THROW 52021, 'DRAFT_CHANGED|Someone else changed this draft. Reload it and try again.', 1;

        UPDATE Configuration.FormVersion
        SET DefinitionJson = @DefinitionJson, ModifiedBy = @UserId, ModifiedAt = @Now
        WHERE FormVersionId = @DraftId;
    END;

    UPDATE Configuration.Form
    SET Name = @Name, Description = @Description, Module = @Module, ModifiedBy = @UserId, ModifiedAt = @Now
    WHERE FormId = @FormId;

    COMMIT;

    SELECT VersionNo, RowVer FROM Configuration.FormVersion WHERE FormVersionId = @DraftId;
END;
GO
