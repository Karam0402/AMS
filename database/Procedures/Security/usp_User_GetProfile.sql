/*
  Result 1: the user, with the effective language, currency and time zone: the user's own when set,
  otherwise the organisation's. Result 2: the user's roles.
*/
CREATE OR ALTER PROCEDURE Security.usp_User_GetProfile
    @TargetUserId   BIGINT,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT u.UserId, u.PublicId, u.UserName, u.DisplayName, u.Email, u.Phone, u.IsActive, u.LastLoginAt, u.MustChangePassword,
           t.TenantId, t.Code AS TenantCode, t.Name AS TenantName,
           COALESCE(u.LanguageCode, s.LanguageCode, 'en') AS LanguageCode,
           RTRIM(COALESCE(u.CurrencyCode, s.CurrencyCode, t.DefaultCurrency)) AS CurrencyCode,
           COALESCE(u.TimeZone, s.TimeZone, t.TimeZoneId) AS TimeZone,
           u.DefaultScreen, l.Code AS LocationCode
    FROM Security.UserAccount AS u
    JOIN Core.Tenant AS t ON t.TenantId = u.TenantId
    LEFT JOIN Core.TenantSetting AS s ON s.TenantId = u.TenantId
    LEFT JOIN Core.Location AS l ON l.LocationId = u.LocationId AND l.IsActive = 1
    WHERE u.UserId = @TargetUserId AND u.IsDeleted = 0;

    SELECT r.RoleId, r.Code, r.Name
    FROM Security.UserRole AS ur
    JOIN Security.Role AS r ON r.RoleId = ur.RoleId AND r.IsDeleted = 0
    WHERE ur.UserId = @TargetUserId
    ORDER BY r.Name;
END;
GO
