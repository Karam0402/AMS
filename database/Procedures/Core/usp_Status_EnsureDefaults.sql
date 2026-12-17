/*
  Gives an organisation that has no statuses yet (a new tenant) the standard set, whose codes match the asset lifecycle.
  Called before statuses are listed or saved, so the standard set is always there first.
*/
CREATE OR ALTER PROCEDURE Core.usp_Status_EnsureDefaults
    @TenantId INT,
    @UserId   BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    IF NOT EXISTS (SELECT 1 FROM Core.Status WHERE TenantId = @TenantId)
        INSERT INTO Core.Status (TenantId, Code, Name, StatusTypeId, SortOrder, CreatedBy)
        SELECT @TenantId, d.Code, d.Name, d.StatusTypeId, d.SortOrder, @UserId
        FROM (VALUES
            (N'INSTORE',   N'In store',  2, 10),
            (N'ALLOCATED', N'Allocated', 1, 20),
            (N'INREPAIR',  N'In repair', 2, 30),
            (N'RETIRED',   N'Retired',   3, 40),
            (N'LOST',      N'Lost',      3, 50),
            (N'DISPOSED',  N'Disposed',  3, 60)
        ) AS d (Code, Name, StatusTypeId, SortOrder)
        WHERE NOT EXISTS (SELECT 1 FROM Core.Status WHERE TenantId = @TenantId);
END;
GO
