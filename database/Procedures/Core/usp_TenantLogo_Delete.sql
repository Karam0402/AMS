/* Removes the organisation's company logo. Removing a logo that is not set does nothing. */
CREATE OR ALTER PROCEDURE Core.usp_TenantLogo_Delete
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @Old NVARCHAR(MAX) = (SELECT FileName, ContentType, SizeBytes FROM Core.TenantLogo WHERE TenantId = @TenantId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    IF @Old IS NULL RETURN;

    BEGIN TRANSACTION;
    DELETE FROM Core.TenantLogo WHERE TenantId = @TenantId;
    DECLARE @EntityId NVARCHAR(64) = CONVERT(NVARCHAR(64), @TenantId);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Platform', @EntityType = N'TenantLogo', @EntityId = @EntityId,
        @Action = 'Delete', @OldValues = @Old, @NewValues = NULL, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
END;
GO
