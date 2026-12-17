/*
  Paging the location and department tables in code order. The unique (TenantId, Code) constraint index carries no
  other columns, so skipping rows for a deep page cost one lookup per skipped row (page 5000 = 250k lookups).
  These narrow covering indexes let the paging step skip rows inside the index itself.
*/
CREATE INDEX IX_Location_Tenant_Code ON Core.Location (TenantId, Code) INCLUDE (Name, IsActive, IsDeleted);
GO
CREATE INDEX IX_Department_Tenant_Code ON Core.Department (TenantId, Code) INCLUDE (Name, IsActive, IsDeleted);
GO
