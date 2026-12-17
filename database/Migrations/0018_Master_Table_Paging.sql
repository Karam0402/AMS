/*
  Paging the location and department tables in code order. The unique (TenantId, Code) constraint index carries no
  other columns, so skipping rows for a deep page cost one lookup per skipped row (page 5000 = 250k lookups).
  These narrow covering indexes let the paging step skip rows inside the index itself.
  IF NOT EXISTS: safe if an index was already built by hand on a large database.
*/
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Location_Tenant_Code' AND object_id = OBJECT_ID(N'Core.Location'))
    CREATE INDEX IX_Location_Tenant_Code ON Core.Location (TenantId, Code) INCLUDE (Name, IsActive, IsDeleted)
        WITH (SORT_IN_TEMPDB = ON);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Department_Tenant_Code' AND object_id = OBJECT_ID(N'Core.Department'))
    CREATE INDEX IX_Department_Tenant_Code ON Core.Department (TenantId, Code) INCLUDE (Name, IsActive, IsDeleted)
        WITH (SORT_IN_TEMPDB = ON);
GO
