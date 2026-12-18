/*
  Creates a user with a temporary password the user must change at first sign-in (valid 72 hours).
  Language, currency and time zone left NULL mean "use the organisation's".
  @RoleCodesJson: ["ADMIN", ...]. Returns the new user's PublicId.
*/
CREATE OR ALTER PROCEDURE Security.usp_User_Create
    @UserName                  NVARCHAR(100),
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
    @PasswordHash              NVARCHAR(500),
    @RoleCodesJson             NVARCHAR(MAX),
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
        SET @DepartmentId = (SELECT DepartmentId FROM Core.Department WHERE TenantId = @TenantId AND Code = @DepartmentCode AND IsActive = 1);
        IF @DepartmentId IS NULL THROW 50103, 'UNKNOWN_DEPARTMENT|The department does not exist.', 1;
    END;
    IF @LocationCode IS NOT NULL
    BEGIN
        SET @LocationId = (SELECT LocationId FROM Core.Location WHERE TenantId = @TenantId AND Code = @LocationCode AND IsActive = 1);
        IF @LocationId IS NULL THROW 50104, 'UNKNOWN_LOCATION|The location does not exist.', 1;
    END;
    IF @ReportingManagerUserName IS NOT NULL
    BEGIN
        SET @ManagerId = (SELECT UserId FROM Security.UserAccount
                          WHERE TenantId = @TenantId AND NormalizedUserName = UPPER(LTRIM(RTRIM(@ReportingManagerUserName)))
                            AND IsDeleted = 0 AND IsActive = 1);
        IF @ManagerId IS NULL THROW 50107, 'UNKNOWN_MANAGER|The reporting manager is not an active user of this organisation.', 1;
    END;

    BEGIN TRANSACTION;

    IF EXISTS (SELECT 1 FROM Security.UserAccount WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND NormalizedUserName = UPPER(LTRIM(RTRIM(@UserName))))
        THROW 52102, 'USER_NAME_TAKEN|Another user already has this user name.', 1;

    INSERT INTO Security.UserAccount (TenantId, UserName, NormalizedUserName, Email, Phone, DisplayName, PasswordHash,
                                      DepartmentId, LocationId, ReportingManagerId, LanguageCode, CurrencyCode, TimeZone, DefaultScreen,
                                      MustChangePassword, TempPasswordExpiresAt, CreatedBy)
    VALUES (@TenantId, LTRIM(RTRIM(@UserName)), UPPER(LTRIM(RTRIM(@UserName))), @Email, @Phone, @DisplayName, @PasswordHash,
            @DepartmentId, @LocationId, @ManagerId, @LanguageCode, @CurrencyCode, @TimeZone, @DefaultScreen,
            1, DATEADD(HOUR, 72, @Now), @UserId);
    DECLARE @NewUserId BIGINT = SCOPE_IDENTITY();

    EXEC Security.usp_User_ApplyRoles @TargetUserId = @NewUserId, @RoleCodesJson = @RoleCodesJson,
        @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;

    DECLARE @PublicId UNIQUEIDENTIFIER = (SELECT PublicId FROM Security.UserAccount WHERE UserId = @NewUserId);
    DECLARE @New NVARCHAR(MAX) = (SELECT LTRIM(RTRIM(@UserName)) AS userName, @DisplayName AS displayName, @Email AS email, @Phone AS phone,
        @DepartmentCode AS department, @LocationCode AS location, @ReportingManagerUserName AS reportingManager,
        @LanguageCode AS language, @CurrencyCode AS currency, @TimeZone AS timeZone, @DefaultScreen AS defaultScreen,
        JSON_QUERY(@RoleCodesJson) AS roles FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    DECLARE @EntityId NVARCHAR(100) = CONVERT(NVARCHAR(100), @PublicId);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Platform', @EntityType = N'User', @EntityId = @EntityId, @Action = 'Create',
        @OldValues = NULL, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;

    COMMIT;
    SELECT @PublicId AS PublicId;
END;
GO
