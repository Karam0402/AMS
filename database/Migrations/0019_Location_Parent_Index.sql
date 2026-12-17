/*
  Deleting a location makes SQL Server check FK_Location_Parent for children by ParentLocationId alone. The existing
  parent index leads with TenantId, so without this index every deleted row scanned the whole table.
  IF NOT EXISTS: it may already have been created by the unused-location clean-up script.
*/
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Location_ParentLocationId' AND object_id = OBJECT_ID(N'Core.Location'))
    CREATE INDEX IX_Location_ParentLocationId ON Core.Location (ParentLocationId) WITH (SORT_IN_TEMPDB = ON);
GO
