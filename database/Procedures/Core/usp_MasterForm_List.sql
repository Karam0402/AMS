/* Which Form Builder form supplies the extra fields of each master (Organization, Department, Location). */
CREATE OR ALTER PROCEDURE Core.usp_MasterForm_List
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT m.MasterType, m.FormCode, f.Name AS FormName, f.PublishedVersionNo
    FROM Core.MasterForm AS m
    LEFT JOIN Configuration.Form AS f ON f.TenantId = m.TenantId AND f.Code = m.FormCode
    WHERE m.TenantId = @TenantId
    ORDER BY m.MasterType;
END;
GO
