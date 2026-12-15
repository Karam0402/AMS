CREATE OR ALTER PROCEDURE Logging.usp_ClientLog_Insert
    @Level          VARCHAR(20),
    @Message        NVARCHAR(2000),
    @Url            NVARCHAR(1000) = NULL,
    @Detail         NVARCHAR(MAX) = NULL,
    @OccurredAt     DATETIME2(3),
    @ClientCorrelationId VARCHAR(64) = NULL,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    INSERT INTO Logging.ClientLog (TenantId, UserId, CorrelationId, Level, Message, Url, Detail, OccurredAt)
    VALUES (@TenantId, @UserId, COALESCE(@ClientCorrelationId, @CorrelationId), @Level, LEFT(@Message, 2000), LEFT(@Url, 1000), @Detail, @OccurredAt);
END;
GO
