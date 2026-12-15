/* Paged user list with filters. @Status: active, inactive or locked. Result 1: rows. Result 2: total count. */
CREATE OR ALTER PROCEDURE Security.usp_User_List
    @Search          NVARCHAR(100) = NULL,
    @RoleCode        NVARCHAR(50) = NULL,
    @Status          VARCHAR(10) = NULL,
    @DepartmentCode  NVARCHAR(50) = NULL,
    @PageNumber      INT = 1,
    @PageSize        INT = 25,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @PageNumber < 1 SET @PageNumber = 1;
    IF @PageSize NOT BETWEEN 1 AND 200 SET @PageSize = 25;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    DECLARE @Pattern NVARCHAR(102) = CASE WHEN NULLIF(LTRIM(RTRIM(@Search)), N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Search)) + N'%' END;

    SELECT u.UserId
    INTO #Match
    FROM Security.UserAccount AS u
    LEFT JOIN Core.Department AS d ON d.DepartmentId = u.DepartmentId
    WHERE u.TenantId = @TenantId
      AND u.IsDeleted = 0
      AND (@Pattern IS NULL OR u.UserName LIKE @Pattern OR u.DisplayName LIKE @Pattern OR u.Email LIKE @Pattern)
      AND (@Status IS NULL
           OR (@Status = 'active' AND u.IsActive = 1)
           OR (@Status = 'inactive' AND u.IsActive = 0)
           OR (@Status = 'locked' AND u.LockoutEndUtc > @Now))
      AND (@DepartmentCode IS NULL OR d.Code = @DepartmentCode)
      AND (@RoleCode IS NULL OR EXISTS (
            SELECT 1 FROM Security.UserRole AS ur JOIN Security.Role AS r ON r.RoleId = ur.RoleId
            WHERE ur.UserId = u.UserId AND r.Code = @RoleCode AND r.IsDeleted = 0));

    SELECT u.PublicId, u.UserName, u.DisplayName, u.Email, u.IsActive, u.LastLoginAt,
           CAST(CASE WHEN u.LockoutEndUtc > @Now THEN 1 ELSE 0 END AS BIT) AS IsLockedOut,
           u.MustChangePassword, d.Code AS DepartmentCode, d.Name AS DepartmentName,
           (SELECT STRING_AGG(r.Name, N', ') WITHIN GROUP (ORDER BY r.Name)
            FROM Security.UserRole AS ur JOIN Security.Role AS r ON r.RoleId = ur.RoleId AND r.IsDeleted = 0
            WHERE ur.UserId = u.UserId) AS Roles
    FROM #Match AS m
    JOIN Security.UserAccount AS u ON u.UserId = m.UserId
    LEFT JOIN Core.Department AS d ON d.DepartmentId = u.DepartmentId
    ORDER BY u.DisplayName, u.UserId
    OFFSET (@PageNumber - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY;

    SELECT COUNT_BIG(*) AS Total FROM #Match;
END;
GO
