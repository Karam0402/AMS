/* System scope: security events can happen before a tenant or user is known (e.g. unknown tenant at sign-in). */
CREATE OR ALTER PROCEDURE Logging.usp_SecurityEvent_Insert
    @EventTenantId  INT = NULL,
    @EventUserId    BIGINT = NULL,
    @UserName       NVARCHAR(100) = NULL,
    @EventType      VARCHAR(50),
    @IsSuccess      BIT,
    @Detail         NVARCHAR(1000) = NULL,
    @ClientIp       VARCHAR(64) = NULL,
    @UserAgent      NVARCHAR(400) = NULL,
    @EventCorrelationId VARCHAR(64) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    INSERT INTO Logging.SecurityEventLog (TenantId, UserId, UserName, EventType, IsSuccess, Detail, ClientIp, UserAgent, CorrelationId)
    VALUES (@EventTenantId, @EventUserId, LEFT(@UserName, 100), @EventType, @IsSuccess, LEFT(@Detail, 1000), @ClientIp, LEFT(@UserAgent, 400), @EventCorrelationId);
END;
GO
