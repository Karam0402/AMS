/* Active users an asset can be given to ("Transferred to"), matched on the start of the user name or display name; top 50.
   With @DepartmentCode: only users of that department, plus users with no department.
   With @AtMyLocation = 1: only users at the signed-in user's location, plus users with no location
   (a signed-in user with no location sees everyone). */
CREATE OR ALTER PROCEDURE Asset.usp_Assignee_Search
    @Search         NVARCHAR(100) = NULL,
    @UserNames      NVARCHAR(MAX) = NULL,
    @DepartmentCode NVARCHAR(50)  = NULL,
    @AtMyLocation   BIT           = 0,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    DECLARE @Like NVARCHAR(210) = CASE WHEN @Search IS NULL THEN NULL
        ELSE REPLACE(REPLACE(REPLACE(@Search, N'[', N'[[]'), N'%', N'[%]'), N'_', N'[_]') + N'%' END;
    DECLARE @MyLocationId INT = CASE WHEN @AtMyLocation = 1 THEN (SELECT LocationId FROM Security.UserAccount WHERE UserId = @UserId AND TenantId = @TenantId) END;

    SELECT TOP (50) u.UserName, u.DisplayName
    FROM Security.UserAccount u
    WHERE u.TenantId = @TenantId AND u.IsActive = 1
      AND (@UserNames IS NULL OR u.NormalizedUserName IN (SELECT UPPER(CAST(j.value AS NVARCHAR(100))) FROM OPENJSON(@UserNames) j))
      AND (@DepartmentCode IS NULL OR u.DepartmentId IS NULL
           OR u.DepartmentId IN (SELECT d.DepartmentId FROM Core.Department d WHERE d.TenantId = @TenantId AND d.Code = @DepartmentCode))
      AND (@MyLocationId IS NULL OR u.LocationId IS NULL OR u.LocationId = @MyLocationId)
      AND (@Like IS NULL OR u.UserName LIKE @Like OR u.DisplayName LIKE @Like OR u.DisplayName LIKE N'% ' + @Like)
    ORDER BY u.DisplayName, u.UserName;
END;
GO
