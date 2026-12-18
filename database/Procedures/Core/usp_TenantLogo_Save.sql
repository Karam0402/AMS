/*
  Sets or replaces the organisation's company logo. PNG, JPEG or SVG up to 512 KB (50110 INVALID_SETTING otherwise).
  The API checks the file's own bytes as well; this is the last line of defence.
*/
CREATE OR ALTER PROCEDURE Core.usp_TenantLogo_Save
    @FileName       NVARCHAR(200),
    @ContentType    VARCHAR(50),
    @Content        VARBINARY(MAX),
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    IF @ContentType IS NULL OR @ContentType NOT IN ('image/png', 'image/jpeg', 'image/svg+xml')
        THROW 50110, 'INVALID_SETTING|The logo must be a PNG, JPG or SVG image.', 1;
    IF @Content IS NULL OR DATALENGTH(@Content) = 0 OR DATALENGTH(@Content) > 524288
        THROW 50110, 'INVALID_SETTING|The logo must be 512 KB or smaller.', 1;
    SET @FileName = COALESCE(NULLIF(LTRIM(RTRIM(@FileName)), N''), N'logo');

    DECLARE @Old NVARCHAR(MAX) = (SELECT FileName, ContentType, SizeBytes FROM Core.TenantLogo WHERE TenantId = @TenantId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);

    BEGIN TRANSACTION;
    IF EXISTS (SELECT 1 FROM Core.TenantLogo WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId)
        UPDATE Core.TenantLogo
        SET FileName = @FileName, ContentType = @ContentType, Content = @Content, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
        WHERE TenantId = @TenantId;
    ELSE
        INSERT INTO Core.TenantLogo (TenantId, FileName, ContentType, Content, ModifiedBy)
        VALUES (@TenantId, @FileName, @ContentType, @Content, @UserId);

    DECLARE @New NVARCHAR(MAX) = (SELECT FileName, ContentType, SizeBytes FROM Core.TenantLogo WHERE TenantId = @TenantId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    DECLARE @EntityId NVARCHAR(64) = CONVERT(NVARCHAR(64), @TenantId);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Platform', @EntityType = N'TenantLogo', @EntityId = @EntityId,
        @Action = 'Update', @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
END;
GO
