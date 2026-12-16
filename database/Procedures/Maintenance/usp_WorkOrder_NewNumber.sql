/* Internal: the next work order number (WO-2026-00001). Creates the WORKORDER sequence on first use. */
CREATE OR ALTER PROCEDURE Maintenance.usp_WorkOrder_NewNumber
    @WorkOrderNo    NVARCHAR(60) OUTPUT,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF NOT EXISTS (SELECT 1 FROM Core.NumberSequence WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND SequenceKey = N'WORKORDER')
        INSERT INTO Core.NumberSequence (TenantId, SequenceKey, Pattern, Padding) VALUES (@TenantId, N'WORKORDER', N'WO-{YYYY}-{N}', 5);
    DECLARE @Number TABLE (FormattedNumber NVARCHAR(100), SequenceValue BIGINT);
    INSERT INTO @Number EXEC Core.usp_NumberSequence_Next @SequenceKey = N'WORKORDER', @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    SET @WorkOrderNo = (SELECT TOP (1) LEFT(FormattedNumber, 60) FROM @Number);
END;
GO
