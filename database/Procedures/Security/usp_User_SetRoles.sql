/* Replaces a user's roles (see usp_User_ApplyRoles for the guards) and records the change. */
CREATE OR ALTER PROCEDURE Security.usp_User_SetRoles
    @TargetPublicId  UNIQUEIDENTIFIER,
    @RoleCodesJson   NVARCHAR(MAX),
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
    DECLARE @Target BIGINT = (SELECT UserId FROM Security.UserAccount WITH (UPDLOCK, HOLDLOCK)
                              WHERE TenantId = @TenantId AND PublicId = @TargetPublicId AND IsDeleted = 0);
    IF @Target IS NULL
        THROW 51101, 'USER_NOT_FOUND|The user was not found.', 1;

    DECLARE @Old NVARCHAR(MAX) = (SELECT r.Code AS role FROM Security.UserRole AS ur JOIN Security.Role AS r ON r.RoleId = ur.RoleId
                                  WHERE ur.UserId = @Target ORDER BY r.Code FOR JSON PATH);

    EXEC Security.usp_User_ApplyRoles @TargetUserId = @Target, @RoleCodesJson = @RoleCodesJson,
        @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;

    UPDATE Security.UserAccount SET ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME() WHERE UserId = @Target;

    DECLARE @New NVARCHAR(MAX) = (SELECT r.Code AS role FROM Security.UserRole AS ur JOIN Security.Role AS r ON r.RoleId = ur.RoleId
                                  WHERE ur.UserId = @Target ORDER BY r.Code FOR JSON PATH);
    DECLARE @EntityId NVARCHAR(100) = CONVERT(NVARCHAR(100), @TargetPublicId);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Platform', @EntityType = N'User', @EntityId = @EntityId, @Action = 'Update',
        @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
END;
GO
