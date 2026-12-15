/*
  AMS foundation: one schema per module, plus the application role.
  The application connects as a user in AmsAppRole, which may only EXECUTE stored procedures.
  It has no direct table permissions; stored procedures reach tables through ownership chaining (all schemas owned by dbo).
*/
IF SCHEMA_ID(N'Core') IS NULL EXEC (N'CREATE SCHEMA Core AUTHORIZATION dbo;');
IF SCHEMA_ID(N'Security') IS NULL EXEC (N'CREATE SCHEMA Security AUTHORIZATION dbo;');
IF SCHEMA_ID(N'Configuration') IS NULL EXEC (N'CREATE SCHEMA Configuration AUTHORIZATION dbo;');
IF SCHEMA_ID(N'Asset') IS NULL EXEC (N'CREATE SCHEMA Asset AUTHORIZATION dbo;');
IF SCHEMA_ID(N'Maintenance') IS NULL EXEC (N'CREATE SCHEMA Maintenance AUTHORIZATION dbo;');
IF SCHEMA_ID(N'Ticket') IS NULL EXEC (N'CREATE SCHEMA Ticket AUTHORIZATION dbo;');
IF SCHEMA_ID(N'AssetAudit') IS NULL EXEC (N'CREATE SCHEMA AssetAudit AUTHORIZATION dbo;');
IF SCHEMA_ID(N'Logging') IS NULL EXEC (N'CREATE SCHEMA Logging AUTHORIZATION dbo;');
IF SCHEMA_ID(N'Reporting') IS NULL EXEC (N'CREATE SCHEMA Reporting AUTHORIZATION dbo;');
-- Provisioning procedures (tenant bootstrap). Never granted to the application role.
IF SCHEMA_ID(N'Admin') IS NULL EXEC (N'CREATE SCHEMA Admin AUTHORIZATION dbo;');
GO

IF DATABASE_PRINCIPAL_ID(N'AmsAppRole') IS NULL
    CREATE ROLE AmsAppRole AUTHORIZATION dbo;
GO

GRANT EXECUTE ON SCHEMA::Core TO AmsAppRole;
GRANT EXECUTE ON SCHEMA::Security TO AmsAppRole;
GRANT EXECUTE ON SCHEMA::Configuration TO AmsAppRole;
GRANT EXECUTE ON SCHEMA::Asset TO AmsAppRole;
GRANT EXECUTE ON SCHEMA::Maintenance TO AmsAppRole;
GRANT EXECUTE ON SCHEMA::Ticket TO AmsAppRole;
GRANT EXECUTE ON SCHEMA::AssetAudit TO AmsAppRole;
GRANT EXECUTE ON SCHEMA::Logging TO AmsAppRole;
GRANT EXECUTE ON SCHEMA::Reporting TO AmsAppRole;
GO
