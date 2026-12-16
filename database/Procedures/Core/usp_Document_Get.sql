/* One document's metadata (including where it is stored) for download, only if it belongs to the given record. */
CREATE OR ALTER PROCEDURE Core.usp_Document_Get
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
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT PublicId, FileName, ContentType, SizeBytes, Sha256, StorageKey
    FROM Core.Document
    WHERE TenantId = @TenantId AND PublicId = @DocumentPublicId AND OwnerModule = @OwnerModule AND OwnerType = @OwnerType AND OwnerId = @OwnerId AND IsDeleted = 0;
END;
GO
