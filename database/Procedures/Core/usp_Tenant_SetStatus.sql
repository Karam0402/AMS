/*
  Suspends (2) or reactivates (1) a customer organisation. SYSTEM organisation only; SYSTEM itself cannot be
  suspended. A suspended tenant cannot sign in, its sessions stop refreshing and its users hold no permissions.
*/
CREATE OR ALTER PROCEDURE Core.usp_Tenant_SetStatus
    @Code            NVARCHAR(50),
    @Status          TINYINT,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    SET XACT_ABORT ON;
    IF NOT EXISTS (SELECT 1 FROM Core.Tenant WHERE TenantId = @TenantId AND Code = N'SYSTEM')
        THROW 53150, 'SYSTEM_ONLY|Only the SYSTEM organisation can manage tenants.', 1;
    IF @Status NOT IN (1, 2)
        THROW 50154, 'INVALID_STATUS|Status must be 1 (active) or 2 (suspended).', 1;
    IF @Code = N'SYSTEM'
        THROW 53151, 'SYSTEM_TENANT|The SYSTEM organisation cannot be suspended.', 1;

    BEGIN TRANSACTION;
    DECLARE @Target INT, @OldStatus TINYINT;
    SELECT @Target = TenantId, @OldStatus = Status FROM Core.Tenant WITH (UPDLOCK, HOLDLOCK) WHERE Code = @Code;
    IF @Target IS NULL
        THROW 51150, 'TENANT_NOT_FOUND|The tenant was not found.', 1;
    IF @OldStatus = 3
        THROW 52154, 'TENANT_CLOSED|A closed tenant cannot be changed.', 1;

    UPDATE Core.Tenant SET Status = @Status, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME() WHERE TenantId = @Target;
    DECLARE @Old NVARCHAR(MAX) = (SELECT @OldStatus AS status FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    DECLARE @New NVARCHAR(MAX) = (SELECT @Status AS status FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'System', @EntityType = N'Tenant', @EntityId = @Code, @Action = 'StatusChange',
        @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
END;
GO
