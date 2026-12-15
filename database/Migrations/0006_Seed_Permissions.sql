/* Phase 1 permission catalogue. Later phases add their module permissions in their own migrations. */
MERGE Security.Permission AS target
USING (VALUES
    (N'Platform.Users.Read',      N'Platform', N'View users'),
    (N'Platform.Users.Manage',    N'Platform', N'Create, edit and deactivate users'),
    (N'Platform.Roles.Read',      N'Platform', N'View roles and permissions'),
    (N'Platform.Roles.Manage',    N'Platform', N'Create and edit roles and their permissions'),
    (N'Platform.Tenant.Manage',   N'Platform', N'Edit organisation settings'),
    (N'Platform.Logs.Read',       N'Platform', N'View API, database and security logs'),
    (N'Platform.Audit.Read',      N'Platform', N'View business audit history')
) AS source (Code, Module, Description)
ON target.Code = source.Code
WHEN MATCHED THEN UPDATE SET Module = source.Module, Description = source.Description, IsActive = 1
WHEN NOT MATCHED THEN INSERT (Code, Module, Description) VALUES (source.Code, source.Module, source.Description);
GO
