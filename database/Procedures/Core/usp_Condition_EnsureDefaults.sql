/*
  Gives an organisation that has no conditions yet (a new tenant) the standard set: New, Good, Fair, Poor and Damaged.
  Called before conditions are listed, offered in a dropdown or checked, so the standard set is always there first.
*/
CREATE OR ALTER PROCEDURE Core.usp_Condition_EnsureDefaults
    @TenantId INT,
    @UserId   BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    IF NOT EXISTS (SELECT 1 FROM Core.Condition WHERE TenantId = @TenantId)
        INSERT INTO Core.Condition (TenantId, Code, Name, IsDamaged, SortOrder, CreatedBy)
        SELECT @TenantId, d.Code, d.Name, d.IsDamaged, d.SortOrder, @UserId
        FROM (VALUES
            ('NEW',     N'New',     0, 10),
            ('GOOD',    N'Good',    0, 20),
            ('FAIR',    N'Fair',    0, 30),
            ('POOR',    N'Poor',    1, 40),
            ('DAMAGED', N'Damaged', 1, 50)
        ) AS d (Code, Name, IsDamaged, SortOrder)
        WHERE NOT EXISTS (SELECT 1 FROM Core.Condition WHERE TenantId = @TenantId);
END;
GO
