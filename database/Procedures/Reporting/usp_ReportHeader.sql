/* The organisation and person a report is printed for. */
CREATE OR ALTER PROCEDURE Reporting.usp_ReportHeader
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    SELECT t.Name AS OrganisationName, u.DisplayName AS UserDisplayName
    FROM Core.Tenant t
    LEFT JOIN Security.UserAccount u ON u.UserId = @UserId AND u.TenantId = t.TenantId
    WHERE t.TenantId = @TenantId;
END;
GO
