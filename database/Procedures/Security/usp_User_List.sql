/* Paged user list. Result 1: rows. Result 2: total count. */
CREATE OR ALTER PROCEDURE Security.usp_User_List
    @Search         NVARCHAR(100) = NULL,
    @PageNumber     INT = 1,
    @PageSize       INT = 25,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    IF @PageNumber < 1 SET @PageNumber = 1;
    IF @PageSize NOT BETWEEN 1 AND 200 SET @PageSize = 25;
    DECLARE @Pattern NVARCHAR(102) = CASE WHEN NULLIF(LTRIM(RTRIM(@Search)), N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Search)) + N'%' END;

    SELECT u.UserId, u.PublicId, u.UserName, u.DisplayName, u.Email, u.IsActive, u.LastLoginAt,
           CAST(CASE WHEN u.LockoutEndUtc > SYSUTCDATETIME() THEN 1 ELSE 0 END AS BIT) AS IsLockedOut
    FROM Security.UserAccount AS u
    WHERE u.TenantId = @TenantId
      AND u.IsDeleted = 0
      AND (@Pattern IS NULL OR u.UserName LIKE @Pattern OR u.DisplayName LIKE @Pattern OR u.Email LIKE @Pattern)
    ORDER BY u.DisplayName, u.UserId
    OFFSET (@PageNumber - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY;

    SELECT COUNT_BIG(*) AS Total
    FROM Security.UserAccount AS u
    WHERE u.TenantId = @TenantId
      AND u.IsDeleted = 0
      AND (@Pattern IS NULL OR u.UserName LIKE @Pattern OR u.DisplayName LIKE @Pattern OR u.Email LIKE @Pattern);
END;
GO
