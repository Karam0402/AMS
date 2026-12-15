/* Soft-deletes a role. System roles and roles that users still hold cannot be deleted. */
CREATE OR ALTER PROCEDURE Security.usp_Role_Delete
    @RoleCode        NVARCHAR(50),
    @ExpectedRowVer  BINARY(8) = NULL,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    BEGIN TRANSACTION;
    DECLARE @RoleId INT, @RowVer BINARY(8), @IsSystem BIT;
    SELECT @RoleId = RoleId, @RowVer = RowVer, @IsSystem = IsSystem
    FROM Security.Role WITH (UPDLOCK, HOLDLOCK)
    WHERE TenantId = @TenantId AND Code = @RoleCode AND IsDeleted = 0;
    IF @RoleId IS NULL
        THROW 51102, 'ROLE_NOT_FOUND|The role was not found.', 1;
    IF @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52104, 'ROLE_CHANGED|Someone else changed this role. Reload and try again.', 1;
    IF @IsSystem = 1
        THROW 52105, 'SYSTEM_ROLE|System roles cannot be deleted.', 1;
    IF EXISTS (SELECT 1 FROM Security.UserRole AS ur JOIN Security.UserAccount AS u ON u.UserId = ur.UserId AND u.IsDeleted = 0
               WHERE ur.RoleId = @RoleId)
        THROW 52106, 'ROLE_IN_USE|Users still hold this role. Remove it from them first.', 1;

    DELETE FROM Security.UserRole WHERE RoleId = @RoleId;  -- only rows of deleted users remain
    UPDATE Security.Role SET IsDeleted = 1, ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME() WHERE RoleId = @RoleId;

    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Platform', @EntityType = N'Role', @EntityId = @RoleCode, @Action = 'Delete',
        @OldValues = NULL, @NewValues = NULL, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
END;
GO
