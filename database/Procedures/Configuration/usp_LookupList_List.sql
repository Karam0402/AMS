/* Dropdown lists with their active item counts. The SYS_ master-data lists (see usp_LookupList_Get) come first. */
CREATE OR ALTER PROCEDURE Configuration.usp_LookupList_List
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT Code, Name, IsActive, ItemCount, IsSystem
    FROM (
        SELECT N'SYS_ASSET_CATEGORIES' AS Code, N'Asset categories' AS Name, CAST(1 AS BIT) AS IsActive,
               (SELECT COUNT(*) FROM Core.Category WHERE TenantId = @TenantId AND IsActive = 1) AS ItemCount, CAST(1 AS BIT) AS IsSystem, 0 AS Grp
        UNION ALL
        SELECT N'SYS_STATUSES', N'Statuses', 1,
               (SELECT COUNT(*) FROM Core.Status WHERE TenantId = @TenantId AND IsActive = 1), 1, 0
        UNION ALL
        SELECT N'SYS_BRANDS', N'Brands', 1,
               (SELECT COUNT(*) FROM Core.Brand WHERE TenantId = @TenantId AND IsActive = 1), 1, 0
        UNION ALL
        SELECT N'SYS_MODELS', N'Models', 1,
               (SELECT COUNT(*) FROM Core.Model WHERE TenantId = @TenantId AND IsActive = 1), 1, 0
        UNION ALL
        SELECT N'SYS_CONDITIONS', N'Conditions', 1,
               (SELECT COUNT(*) FROM Core.Condition WHERE TenantId = @TenantId AND IsActive = 1), 1, 0
        UNION ALL
        SELECT N'SYS_LANGUAGES', N'Languages', 1,
               (SELECT COUNT(*) FROM Core.Language WHERE IsActive = 1), 1, 0
        UNION ALL
        SELECT N'SYS_CURRENCIES', N'Currencies', 1,
               (SELECT COUNT(*) FROM Core.Currency WHERE IsActive = 1), 1, 0
        UNION ALL
        SELECT N'SYS_VENDORS', N'Vendors', 1,
               (SELECT COUNT(*) FROM Core.Vendor WHERE TenantId = @TenantId AND IsActive = 1), 1, 0
        UNION ALL
        SELECT N'SYS_DEPARTMENTS', N'Departments', 1,
               (SELECT COUNT(*) FROM Core.Department WHERE TenantId = @TenantId AND IsDeleted = 0 AND IsActive = 1), 1, 0
        UNION ALL
        SELECT N'SYS_LOCATIONS', N'Locations', 1,
               (SELECT COUNT(*) FROM Core.Location WHERE TenantId = @TenantId AND IsDeleted = 0 AND IsActive = 1), 1, 0
        UNION ALL
        SELECT l.Code, l.Name, l.IsActive,
               (SELECT COUNT(*) FROM Configuration.LookupItem AS i WHERE i.LookupListId = l.LookupListId AND i.IsActive = 1), 0, 1
        FROM Configuration.LookupList AS l
        WHERE l.TenantId = @TenantId
    ) AS x
    ORDER BY x.Grp, x.Name, x.Code;
END;
GO
