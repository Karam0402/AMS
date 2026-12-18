/*
  My Profile: the signed-in user's own details, as they saved them (language and currency NULL = the organisation's),
  with the organisation's values so the screen can say what "not set" means. The user changes them with
  Security.usp_User_SaveMyProfile; no Users permission is needed for either.
*/
CREATE OR ALTER PROCEDURE Security.usp_User_GetMyProfile
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT u.UserName, u.DisplayName, u.Email, u.Phone, u.LanguageCode, RTRIM(u.CurrencyCode) AS CurrencyCode,
           l.Code AS LocationCode, l.Name AS LocationName, u.DefaultScreen,
           COALESCE(s.LanguageCode, 'en') AS OrganizationLanguageCode,
           RTRIM(COALESCE(s.CurrencyCode, t.DefaultCurrency)) AS OrganizationCurrencyCode,
           u.RowVer
    FROM Security.UserAccount AS u
    JOIN Core.Tenant AS t ON t.TenantId = u.TenantId
    LEFT JOIN Core.TenantSetting AS s ON s.TenantId = u.TenantId
    LEFT JOIN Core.Location AS l ON l.LocationId = u.LocationId
    WHERE u.UserId = @UserId AND u.TenantId = @TenantId AND u.IsDeleted = 0;
END;
GO
