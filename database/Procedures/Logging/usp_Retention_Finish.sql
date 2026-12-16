/* Marks tonight's clean-up for the caller's tenant as finished (or failed, with the reason). */
CREATE OR ALTER PROCEDURE Logging.usp_Retention_Finish
    @RunDate        DATE,
    @Succeeded      BIT,
    @ErrorMessage   NVARCHAR(2000) = NULL,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    IF NOT EXISTS (SELECT 1 FROM Logging.RetentionRun WHERE TenantId = @TenantId AND RunDate = @RunDate)
        INSERT INTO Logging.RetentionRun (TenantId, RunDate) VALUES (@TenantId, @RunDate);

    UPDATE Logging.RetentionRun
    SET EndedAt = SYSUTCDATETIME(), Status = CASE WHEN @Succeeded = 1 THEN 'Completed' ELSE 'Failed' END,
        ErrorMessage = CASE WHEN @Succeeded = 1 THEN NULL ELSE LEFT(@ErrorMessage, 2000) END
    WHERE TenantId = @TenantId AND RunDate = @RunDate;
END;
GO
