/*
  Changes a user's details, preferences and active flag. Deactivating ends all the user's sessions.
  Language, currency and time zone left NULL mean "use the organisation's".
  The reporting manager is another active user, and cannot be the user or someone who reports to the user.
  @ExpectedRowVer guards against overwriting someone else's change.
*/
CREATE OR ALTER PROCEDURE Security.usp_User_Update
    @TargetPublicId            UNIQUEIDENTIFIER,
    @DisplayName               NVARCHAR(200),
    @Email                     NVARCHAR(256) = NULL,
    @Phone                     NVARCHAR(50) = NULL,
    @DepartmentCode            NVARCHAR(50) = NULL,
    @LocationCode              NVARCHAR(50) = NULL,
    @ReportingManagerUserName  NVARCHAR(100) = NULL,
    @LanguageCode              VARCHAR(10) = NULL,
    @CurrencyCode              CHAR(3) = NULL,
    @TimeZone                  NVARCHAR(64) = NULL,
    @DefaultScreen             NVARCHAR(100) = NULL,
    @IsActive                  BIT,
    @ExpectedRowVer            BINARY(8) = NULL,
    @TenantId                  INT,
    @UserId                    BIGINT,
    @CorrelationId             VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    DECLARE @DepartmentId INT = NULL, @LocationId INT = NULL, @ManagerId BIGINT = NULL;
    IF @DepartmentCode IS NOT NULL
    BEGIN
        SET @DepartmentId = (SELECT DepartmentId FROM Core.Department WHERE TenantId = @TenantId AND Code = @DepartmentCode);
        IF @DepartmentId IS NULL THROW 50103, 'UNKNOWN_DEPARTMENT|The department does not exist.', 1;
    END;
    IF @LocationCode IS NOT NULL
    BEGIN
        SET @LocationId = (SELECT LocationId FROM Core.Location WHERE TenantId = @TenantId AND Code = @LocationCode);
        IF @LocationId IS NULL THROW 50104, 'UNKNOWN_LOCATION|The location does not exist.', 1;
    END;
    IF @ReportingManagerUserName IS NOT NULL
    BEGIN
        SET @ManagerId = (SELECT UserId FROM Security.UserAccount
                          WHERE TenantId = @TenantId AND NormalizedUserName = UPPER(LTRIM(RTRIM(@ReportingManagerUserName))) AND IsDeleted = 0);
        IF @ManagerId IS NULL THROW 50107, 'UNKNOWN_MANAGER|The reporting manager is not a user of this organisation.', 1;
    END;

    BEGIN TRANSACTION;

    DECLARE @Target BIGINT, @RowVer BINARY(8), @WasActive BIT;
    SELECT @Target = UserId, @RowVer = RowVer, @WasActive = IsActive
    FROM Security.UserAccount WITH (UPDLOCK, HOLDLOCK)
    WHERE TenantId = @TenantId AND PublicId = @TargetPublicId AND IsDeleted = 0;
    IF @Target IS NULL
        THROW 51101, 'USER_NOT_FOUND|The user was not found.', 1;
    IF @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52103, 'USER_CHANGED|Someone else changed this user. Reload and try again.', 1;
    IF @Target = @UserId AND @IsActive = 0
        THROW 53104, 'OWN_ACCOUNT|You cannot deactivate your own account.', 1;
    IF @ManagerId = @Target
        THROW 50108, 'INVALID_MANAGER|A user cannot report to themselves.', 1;
    IF @ManagerId IS NOT NULL
    BEGIN
        -- Walk up from the new manager: reaching this user would make a loop.
        DECLARE @Loop BIT = 0;
        ;WITH chain AS (
            SELECT UserId, ReportingManagerId, 1 AS Hops FROM Security.UserAccount WHERE UserId = @ManagerId
            UNION ALL
            SELECT u.UserId, u.ReportingManagerId, c.Hops + 1
            FROM chain AS c JOIN Security.UserAccount AS u ON u.UserId = c.ReportingManagerId
            WHERE c.Hops < 50)
        SELECT @Loop = 1 FROM chain WHERE ReportingManagerId = @Target;
        IF @Loop = 1
            THROW 50108, 'INVALID_MANAGER|The reporting manager already reports to this user.', 1;
    END;

    DECLARE @Old NVARCHAR(MAX) = (
        SELECT u.DisplayName AS displayName, u.Email AS email, u.Phone AS phone, d.Code AS department, l.Code AS location,
               m.UserName AS reportingManager, u.LanguageCode AS language, RTRIM(u.CurrencyCode) AS currency, u.TimeZone AS timeZone,
               u.DefaultScreen AS defaultScreen, u.IsActive AS isActive
        FROM Security.UserAccount AS u
        LEFT JOIN Core.Department AS d ON d.DepartmentId = u.DepartmentId
        LEFT JOIN Core.Location AS l ON l.LocationId = u.LocationId
        LEFT JOIN Security.UserAccount AS m ON m.UserId = u.ReportingManagerId
        WHERE u.UserId = @Target FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);

    UPDATE Security.UserAccount
    SET DisplayName = @DisplayName, Email = @Email, Phone = @Phone, DepartmentId = @DepartmentId, LocationId = @LocationId,
        ReportingManagerId = @ManagerId, LanguageCode = @LanguageCode, CurrencyCode = @CurrencyCode, TimeZone = @TimeZone,
        DefaultScreen = @DefaultScreen,
        IsActive = @IsActive, ModifiedBy = @UserId, ModifiedAt = @Now,
        SecurityStamp = CASE WHEN @IsActive = 0 AND @WasActive = 1 THEN NEWID() ELSE SecurityStamp END
    WHERE UserId = @Target;

    IF @IsActive = 0 AND @WasActive = 1
    BEGIN
        UPDATE Security.RefreshToken SET RevokedAt = @Now, RevokedReason = 'Admin'
        WHERE UserId = @Target AND RevokedAt IS NULL;
        EXEC Security.usp_Tenant_AssertAdministrator @TenantId = @TenantId;
    END;

    DECLARE @New NVARCHAR(MAX) = (SELECT @DisplayName AS displayName, @Email AS email, @Phone AS phone,
        @DepartmentCode AS department, @LocationCode AS location, @ReportingManagerUserName AS reportingManager,
        @LanguageCode AS language, @CurrencyCode AS currency, @TimeZone AS timeZone, @DefaultScreen AS defaultScreen,
        @IsActive AS isActive FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    DECLARE @EntityId NVARCHAR(100) = CONVERT(NVARCHAR(100), @TargetPublicId);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Platform', @EntityType = N'User', @EntityId = @EntityId, @Action = 'Update',
        @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;

    COMMIT;
    SELECT CAST(CASE WHEN @IsActive = 0 AND @WasActive = 1 THEN 1 ELSE 0 END AS BIT) AS Deactivated;
END;
GO
