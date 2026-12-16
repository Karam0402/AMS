/* Marks a document deleted (the file is kept for audit). Returns the number of rows changed. */
CREATE OR ALTER PROCEDURE Core.usp_Document_Delete
    @DocumentPublicId UNIQUEIDENTIFIER,
    @OwnerModule      NVARCHAR(30),
    @OwnerType        NVARCHAR(50),
    @OwnerId          NVARCHAR(64),
    @TenantId         INT,
    @UserId           BIGINT,
    @CorrelationId    VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    BEGIN TRANSACTION;
    DECLARE @FileName NVARCHAR(255);
    UPDATE Core.Document SET IsDeleted = 1, DeletedBy = @UserId, DeletedAt = SYSUTCDATETIME(), @FileName = FileName
    WHERE TenantId = @TenantId AND PublicId = @DocumentPublicId AND OwnerModule = @OwnerModule AND OwnerType = @OwnerType AND OwnerId = @OwnerId AND IsDeleted = 0;
    IF @@ROWCOUNT = 0 THROW 51430, 'DOCUMENT_NOT_FOUND|The document does not exist.', 1;
    DECLARE @Old NVARCHAR(MAX) = (SELECT @FileName AS fileName FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    DECLARE @Entity NVARCHAR(64) = LEFT(@OwnerType + N':' + @OwnerId, 64);
    EXEC Logging.usp_BusinessAudit_Insert @Module = @OwnerModule, @EntityType = N'Document', @EntityId = @Entity, @Action = 'Delete',
         @OldValues = @Old, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT 1 AS Deleted;
END;
GO
