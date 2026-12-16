/* Links a published Form Builder form to a master for its extra fields, or removes the link when @FormCode is null. */
CREATE OR ALTER PROCEDURE Core.usp_MasterForm_Save
    @MasterType      VARCHAR(20),
    @FormCode        NVARCHAR(30) = NULL,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    SET XACT_ABORT ON;
    IF @MasterType NOT IN ('Organization', 'Department', 'Location')
        THROW 50151, 'INVALID_MASTER|The master must be Organization, Department or Location.', 1;
    IF @FormCode IS NOT NULL AND NOT EXISTS (
        SELECT 1 FROM Configuration.Form WHERE TenantId = @TenantId AND Code = @FormCode AND PublishedVersionNo IS NOT NULL)
        THROW 50152, 'FORM_NOT_PUBLISHED|The form does not exist or has not been published.', 1;

    BEGIN TRANSACTION;
    DECLARE @Old NVARCHAR(30) = (SELECT FormCode FROM Core.MasterForm WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND MasterType = @MasterType);
    IF @FormCode IS NULL
        DELETE FROM Core.MasterForm WHERE TenantId = @TenantId AND MasterType = @MasterType;
    ELSE IF @Old IS NULL
        INSERT INTO Core.MasterForm (TenantId, MasterType, FormCode, ModifiedBy) VALUES (@TenantId, @MasterType, @FormCode, @UserId);
    ELSE
        UPDATE Core.MasterForm SET FormCode = @FormCode, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
        WHERE TenantId = @TenantId AND MasterType = @MasterType;

    DECLARE @OldJson NVARCHAR(MAX) = (SELECT @Old AS form FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    DECLARE @NewJson NVARCHAR(MAX) = (SELECT @FormCode AS form FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    DECLARE @EntityId NVARCHAR(64) = @MasterType;
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Platform', @EntityType = N'MasterForm', @EntityId = @EntityId, @Action = 'Update',
        @OldValues = @OldJson, @NewValues = @NewJson, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
END;
GO
