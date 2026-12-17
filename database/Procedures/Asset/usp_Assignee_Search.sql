/* Active users an asset can be given to ("Transferred to"), matched on the start of the user name or display name; top 50. */
CREATE OR ALTER PROCEDURE Asset.usp_Assignee_Search
    @Search         NVARCHAR(100) = NULL,
    @UserNames      NVARCHAR(MAX) = NULL,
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

    SELECT TOP (50) u.UserName, u.DisplayName
    FROM Security.UserAccount u
    WHERE u.TenantId = @TenantId AND u.IsActive = 1
      AND (@UserNames IS NULL OR u.NormalizedUserName IN (SELECT UPPER(CAST(j.value AS NVARCHAR(100))) FROM OPENJSON(@UserNames) j))
      AND (@Like IS NULL OR u.UserName LIKE @Like OR u.DisplayName LIKE @Like OR u.DisplayName LIKE N'% ' + @Like)
    ORDER BY u.DisplayName, u.UserName;
END;
GO
