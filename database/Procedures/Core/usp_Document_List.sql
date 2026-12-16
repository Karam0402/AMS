/* The documents attached to one record, newest first. */
CREATE OR ALTER PROCEDURE Core.usp_Document_List
    @OwnerModule    NVARCHAR(30),
    @OwnerType      NVARCHAR(50),
    @OwnerId        NVARCHAR(64),
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT d.PublicId, d.FileName, d.ContentType, d.SizeBytes, d.Category, u.DisplayName AS UploadedByName, d.UploadedAt
    FROM Core.Document d
    LEFT JOIN Security.UserAccount u ON u.UserId = d.UploadedBy
    WHERE d.TenantId = @TenantId AND d.OwnerModule = @OwnerModule AND d.OwnerType = @OwnerType AND d.OwnerId = @OwnerId AND d.IsDeleted = 0
    ORDER BY d.DocumentId DESC;
END;
GO
