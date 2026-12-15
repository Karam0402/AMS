/* Returns the next formatted number for a tenant sequence, e.g. AST-2026-00418. Safe under concurrency. */
CREATE OR ALTER PROCEDURE Core.usp_NumberSequence_Next
    @SequenceKey   NVARCHAR(50),
    @TenantId      INT,
    @UserId        BIGINT,
    @CorrelationId VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    DECLARE @Year SMALLINT = YEAR(@Now);
    DECLARE @Value BIGINT, @Pattern NVARCHAR(100), @Padding TINYINT;

    UPDATE Core.NumberSequence
    SET @Value = CASE WHEN ResetYearly = 1 AND ISNULL(CurrentYear, @Year) <> @Year THEN 1 ELSE NextValue END,
        NextValue = CASE WHEN ResetYearly = 1 AND ISNULL(CurrentYear, @Year) <> @Year THEN 2 ELSE NextValue + 1 END,
        CurrentYear = @Year,
        ModifiedAt = @Now,
        @Pattern = Pattern,
        @Padding = Padding
    WHERE TenantId = @TenantId AND SequenceKey = @SequenceKey;

    IF @@ROWCOUNT = 0
        THROW 51010, 'SEQUENCE_NOT_FOUND|The number sequence is not configured.', 1;

    DECLARE @Number NVARCHAR(20) = RIGHT(REPLICATE(N'0', @Padding) + CAST(@Value AS NVARCHAR(20)), CASE WHEN LEN(CAST(@Value AS NVARCHAR(20))) > @Padding THEN LEN(CAST(@Value AS NVARCHAR(20))) ELSE @Padding END);

    SELECT REPLACE(REPLACE(REPLACE(REPLACE(@Pattern,
               N'{YYYY}', CAST(@Year AS NCHAR(4))),
               N'{YY}', RIGHT(CAST(@Year AS NCHAR(4)), 2)),
               N'{MM}', RIGHT(N'0' + CAST(MONTH(@Now) AS NVARCHAR(2)), 2)),
               N'{N}', @Number) AS FormattedNumber,
           @Value AS SequenceValue;
END;
GO
