/* Records an uploaded file's metadata after the file has been stored. Returns PublicId. */
CREATE OR ALTER PROCEDURE Core.usp_Document_Create
    @OwnerModule    NVARCHAR(30),
    @OwnerType      NVARCHAR(50),
    @OwnerId        NVARCHAR(64),
    @FileName       NVARCHAR(255),
    @ContentType    NVARCHAR(100),
    @SizeBytes      BIGINT,
    @Sha256         CHAR(64),
    @StorageKey     NVARCHAR(200),
    @Category       NVARCHAR(30) = N'Document',
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF (SELECT COUNT(*) FROM Core.Document WHERE TenantId = @TenantId AND OwnerModule = @OwnerModule AND OwnerType = @OwnerType AND OwnerId = @OwnerId AND IsDeleted = 0) >= 100
        THROW 50430, 'TOO_MANY_DOCUMENTS|A record can have at most 100 documents.', 1;

    BEGIN TRANSACTION;
    DECLARE @Ids TABLE (PublicId UNIQUEIDENTIFIER);
    INSERT INTO Core.Document (TenantId, OwnerModule, OwnerType, OwnerId, FileName, ContentType, SizeBytes, Sha256, StorageKey, Category, UploadedBy)
    OUTPUT inserted.PublicId INTO @Ids
    VALUES (@TenantId, @OwnerModule, @OwnerType, @OwnerId, @FileName, @ContentType, @SizeBytes, @Sha256, @StorageKey, @Category, @UserId);
    DECLARE @New NVARCHAR(MAX) = (SELECT @FileName AS fileName, @SizeBytes AS sizeBytes, @Category AS category FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    DECLARE @Entity NVARCHAR(64) = LEFT(@OwnerType + N':' + @OwnerId, 64);
    EXEC Logging.usp_BusinessAudit_Insert @Module = @OwnerModule, @EntityType = N'Document', @EntityId = @Entity, @Action = 'Create',
         @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT PublicId FROM @Ids;
END;
GO
