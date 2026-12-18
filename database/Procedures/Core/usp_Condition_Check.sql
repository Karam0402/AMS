/*
  Stops with INVALID_CONDITION unless @Condition is an active condition of the organisation (Core.Condition).
  NULL passes. @Current is the value already saved: keeping it passes even if that condition was deactivated since.
*/
CREATE OR ALTER PROCEDURE Core.usp_Condition_Check
    @Condition  VARCHAR(20),
    @Current    VARCHAR(20) = NULL,
    @TenantId   INT,
    @UserId     BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    IF @Condition IS NULL OR @Condition = @Current RETURN;
    EXEC Core.usp_Condition_EnsureDefaults @TenantId = @TenantId, @UserId = @UserId;
    IF NOT EXISTS (SELECT 1 FROM Core.Condition WHERE TenantId = @TenantId AND Code = @Condition AND IsActive = 1)
        THROW 50423, 'INVALID_CONDITION|The condition does not exist or is inactive. Choose one from Application Master › Conditions.', 1;
END;
GO
