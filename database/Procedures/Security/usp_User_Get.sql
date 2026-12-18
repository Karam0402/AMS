/*
  One user for the edit panel. Result 1: the user, with their own language, currency and time zone (NULL = the
  organisation's) and the organisation's values beside them. Result 2: role codes.
*/
CREATE OR ALTER PROCEDURE Security.usp_User_Get
    @TargetPublicId  UNIQUEIDENTIFIER,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @Target BIGINT = (SELECT UserId FROM Security.UserAccount WHERE TenantId = @TenantId AND PublicId = @TargetPublicId AND IsDeleted = 0);
    IF @Target IS NULL
        THROW 51101, 'USER_NOT_FOUND|The user was not found.', 1;

    SELECT u.PublicId, u.UserName, u.DisplayName, u.Email, u.Phone, u.IsActive, u.LastLoginAt,
           CAST(CASE WHEN u.LockoutEndUtc > SYSUTCDATETIME() THEN 1 ELSE 0 END AS BIT) AS IsLockedOut, u.LockoutEndUtc,
           u.MustChangePassword, u.PasswordChangedAt, u.CreatedAt, u.ModifiedAt,
           d.Code AS DepartmentCode, d.Name AS DepartmentName, l.Code AS LocationCode, l.Name AS LocationName,
           m.UserName AS ReportingManagerUserName, m.DisplayName AS ReportingManagerName, m.Email AS ReportingManagerEmail,
           u.LanguageCode, RTRIM(u.CurrencyCode) AS CurrencyCode, u.TimeZone, u.DefaultScreen,
           COALESCE(s.LanguageCode, 'en') AS OrganizationLanguageCode,
           RTRIM(COALESCE(s.CurrencyCode, t.DefaultCurrency)) AS OrganizationCurrencyCode,
           COALESCE(s.TimeZone, t.TimeZoneId) AS OrganizationTimeZone,
           u.RowVer
    FROM Security.UserAccount AS u
    JOIN Core.Tenant AS t ON t.TenantId = u.TenantId
    LEFT JOIN Core.TenantSetting AS s ON s.TenantId = u.TenantId
    LEFT JOIN Core.Department AS d ON d.DepartmentId = u.DepartmentId
    LEFT JOIN Core.Location AS l ON l.LocationId = u.LocationId
    LEFT JOIN Security.UserAccount AS m ON m.UserId = u.ReportingManagerId
    WHERE u.UserId = @Target;

    SELECT r.Code, r.Name
    FROM Security.UserRole AS ur JOIN Security.Role AS r ON r.RoleId = ur.RoleId AND r.IsDeleted = 0
    WHERE ur.UserId = @Target
    ORDER BY r.Name;
END;
GO
