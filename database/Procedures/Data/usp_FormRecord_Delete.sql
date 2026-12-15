/* Soft-deletes a record and frees its unique values. History and audit keep the last data. */
CREATE OR ALTER PROCEDURE Data.usp_FormRecord_Delete
    @FormCode        NVARCHAR(30),
    @RecordId        UNIQUEIDENTIFIER,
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

    BEGIN TRANSACTION;

    DECLARE @Id BIGINT, @RowVer BINARY(8), @OldData NVARCHAR(MAX), @VersionNo INT;
    SELECT @Id = r.RecordId, @RowVer = r.RowVer, @OldData = r.DataJson, @VersionNo = r.FormVersionNo
    FROM Data.FormRecord AS r WITH (UPDLOCK, HOLDLOCK)
    JOIN Configuration.Form AS f ON f.FormId = r.FormId
    WHERE r.TenantId = @TenantId AND f.Code = @FormCode AND r.PublicId = @RecordId AND r.IsDeleted = 0;
    IF @Id IS NULL
        THROW 51022, 'RECORD_NOT_FOUND|The record was not found.', 1;
    IF @ExpectedRowVer IS NULL OR @ExpectedRowVer <> @RowVer
        THROW 52026, 'RECORD_CHANGED|Someone else changed this record. Reload it and try again.', 1;

    UPDATE Data.FormRecord SET IsDeleted = 1, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME() WHERE RecordId = @Id;
    DELETE FROM Data.FormRecordIndex WHERE RecordId = @Id;

    INSERT INTO Data.FormRecordHistory (TenantId, RecordId, ChangeType, FormVersionNo, OldDataJson, ChangedBy, CorrelationId)
    VALUES (@TenantId, @Id, 'Delete', @VersionNo, @OldData, @UserId, @CorrelationId);

    DECLARE @EntityType NVARCHAR(100) = N'Form.' + @FormCode;
    DECLARE @EntityId NVARCHAR(64) = CONVERT(NVARCHAR(36), @RecordId);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Forms', @EntityType = @EntityType, @EntityId = @EntityId, @Action = 'Delete',
        @OldValues = @OldData, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;

    COMMIT;
END;
GO
