/*
  Tenant isolation enforced by SQL Server.
  The API writes TenantId into SESSION_CONTEXT (read-only) when it opens a connection. The filter predicate hides
  other tenants' rows and the block predicate rejects writes for another tenant, even if a procedure forgets
  a WHERE TenantId clause. There is no bypass: administrators must set SESSION_CONTEXT to read tenant data.
*/
CREATE FUNCTION Security.fn_TenantAccessPredicate (@TenantId INT)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN
    SELECT 1 AS AccessGranted
    WHERE @TenantId = CAST(SESSION_CONTEXT(N'TenantId') AS INT);
GO

CREATE SECURITY POLICY Security.TenantIsolationPolicy
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.Organization,
    ADD BLOCK  PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.Organization,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.Location,
    ADD BLOCK  PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.Location,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.Department,
    ADD BLOCK  PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.Department,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.NumberSequence,
    ADD BLOCK  PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.NumberSequence,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Security.UserAccount,
    ADD BLOCK  PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Security.UserAccount,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Security.Role,
    ADD BLOCK  PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Security.Role,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Security.RolePermission,
    ADD BLOCK  PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Security.RolePermission,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Security.UserRole,
    ADD BLOCK  PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Security.UserRole,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Security.RefreshToken,
    ADD BLOCK  PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Security.RefreshToken
WITH (STATE = ON);
GO
