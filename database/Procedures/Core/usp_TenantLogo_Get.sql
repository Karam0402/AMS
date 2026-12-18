/*
  The organisation's company logo, or no row when none is set. Any signed-in user of the tenant may read it:
  it is shown in the top bar, on report exports and on labels.
*/
CREATE OR ALTER PROCEDURE Core.usp_TenantLogo_Get
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT FileName, ContentType, Content, SizeBytes, ModifiedAt, RowVer
    FROM Core.TenantLogo WHERE TenantId = @TenantId;
END;
GO
