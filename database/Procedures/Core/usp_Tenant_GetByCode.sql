/* System scope: resolves a tenant at sign-in, before a tenant context exists. Returns only what login needs. */
CREATE OR ALTER PROCEDURE Core.usp_Tenant_GetByCode
    @Code NVARCHAR(50)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TenantId, PublicId, Code, Name, Status
    FROM Core.Tenant
    WHERE Code = @Code;
END;
GO
