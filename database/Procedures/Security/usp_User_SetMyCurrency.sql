/*
  The signed-in user's own display currency (the Currency picker in the profile menu). NULL goes back to the organisation's.
  Only an active currency can be chosen. Amounts are shown with its symbol; they are not converted.
*/
CREATE OR ALTER PROCEDURE Security.usp_User_SetMyCurrency
    @CurrencyCode   CHAR(3) = NULL,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @CurrencyCode IS NOT NULL AND NOT EXISTS (SELECT 1 FROM Core.Currency WHERE CurrencyCode = @CurrencyCode AND IsActive = 1)
        THROW 50962, 'UNKNOWN_CURRENCY|Choose one of the currencies on offer.', 1;

    DECLARE @Old CHAR(3);
    SELECT @Old = CurrencyCode FROM Security.UserAccount WHERE UserId = @UserId AND TenantId = @TenantId;
    IF @@ROWCOUNT = 0
        THROW 51951, 'USER_NOT_FOUND|The user does not exist.', 1;

    BEGIN TRANSACTION;
    UPDATE Security.UserAccount SET CurrencyCode = @CurrencyCode, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
    WHERE UserId = @UserId AND TenantId = @TenantId;
    DECLARE @OldJson NVARCHAR(MAX) = (SELECT RTRIM(@Old) AS currencyCode FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    DECLARE @NewJson NVARCHAR(MAX) = (SELECT @CurrencyCode AS currencyCode FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    DECLARE @Id NVARCHAR(64) = CAST(@UserId AS NVARCHAR(64));
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Platform', @EntityType = N'User', @EntityId = @Id, @Action = 'Update',
         @ChangedFields = N'["currencyCode"]', @OldValues = @OldJson, @NewValues = @NewJson, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
END;
GO
