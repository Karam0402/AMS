/*
  Bulk import of up to 5,000 locations from a JSON array of {code, name, parentCode, locationType, address}.
  New codes are added; existing codes have their name, type and address updated (moving an existing
  location is done one at a time on the edit screen). Parents may be existing locations or rows earlier or later in the file.
  All or nothing: with @ValidateOnly = 1, or if any row has a problem, nothing is saved.
  Result 1: one row per problem (RowNo, Code, Message). Result 2: Inserted, Updated, Saved (bit).
*/
CREATE OR ALTER PROCEDURE Core.usp_Location_Import
    @RowsJson       NVARCHAR(MAX),
    @ValidateOnly   BIT = 1,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    SET XACT_ABORT ON;
    IF ISJSON(@RowsJson) = 0 OR LEFT(LTRIM(@RowsJson), 1) <> N'['
        THROW 50309, 'INVALID_IMPORT|The import must be a JSON array of rows.', 1;

    CREATE TABLE #Row (
        RowNo INT PRIMARY KEY, Code NVARCHAR(60) NULL, Name NVARCHAR(210) NULL, ParentCode NVARCHAR(60) NULL, LocationType NVARCHAR(30) NULL, Address NVARCHAR(500) NULL,
        ExistingId INT NULL, ExistingParentId INT NULL, ParentId INT NULL, Depth INT NULL, Error NVARCHAR(200) NULL);

    INSERT INTO #Row (RowNo, Code, Name, ParentCode, LocationType, Address)
    SELECT CAST(k.[key] AS INT) + 1, NULLIF(LTRIM(RTRIM(j.Code)), N''), NULLIF(LTRIM(RTRIM(j.Name)), N''), NULLIF(LTRIM(RTRIM(j.ParentCode)), N''), NULLIF(LTRIM(RTRIM(j.LocationType)), N''), NULLIF(LTRIM(RTRIM(j.Address)), N'')
    FROM OPENJSON(@RowsJson) AS k
    CROSS APPLY OPENJSON(k.value) WITH (
        Code          NVARCHAR(60)  '$.code',
        Name          NVARCHAR(210) '$.name',
        ParentCode    NVARCHAR(60)  '$.parentCode',
        LocationType  NVARCHAR(30)  '$.locationType',
        Address       NVARCHAR(500) '$.address'
    ) AS j;

    IF (SELECT COUNT(*) FROM #Row) = 0
        THROW 50309, 'INVALID_IMPORT|The import has no rows.', 1;
    IF (SELECT COUNT(*) FROM #Row) > 5000
        THROW 50305, 'IMPORT_TOO_LARGE|Import at most 5,000 rows at a time.', 1;

    UPDATE #Row SET Error = N'Code is required.' WHERE Code IS NULL;
    UPDATE #Row SET Error = N'Name is required.' WHERE Error IS NULL AND Name IS NULL;
    UPDATE #Row SET Error = N'Code is longer than 50 characters.' WHERE Error IS NULL AND LEN(Code) > 50;
    UPDATE #Row SET Error = N'Name is longer than 200 characters.' WHERE Error IS NULL AND LEN(Name) > 200;
    UPDATE #Row SET Error = N'Parent code is longer than 50 characters.' WHERE Error IS NULL AND LEN(ParentCode) > 50;
    UPDATE #Row SET Error = N'A location cannot be its own parent.' WHERE Error IS NULL AND ParentCode = Code;
    UPDATE #Row SET Error = N'Unknown location type.' WHERE Error IS NULL AND LocationType IS NOT NULL AND LocationType NOT IN (N'Country', N'State', N'District', N'SubDistrict', N'City', N'Town', N'Village', N'Site', N'Building', N'Floor', N'Room', N'Area');
    UPDATE #Row SET Error = N'Address is longer than 500 characters.' WHERE Error IS NULL AND LEN(Address) > 500;
    UPDATE r SET Error = N'This code appears more than once in the file.'
    FROM #Row AS r WHERE r.Error IS NULL AND (SELECT COUNT(*) FROM #Row AS o WHERE o.Code = r.Code) > 1;

    UPDATE r SET ExistingId = x.LocationId, ExistingParentId = x.ParentLocationId
    FROM #Row AS r JOIN Core.Location AS x ON x.TenantId = @TenantId AND x.Code = r.Code AND x.IsDeleted = 0;

    -- Parents that already exist.
    UPDATE r SET ParentId = p.LocationId, Depth = p.Depth + 1
    FROM #Row AS r JOIN Core.Location AS p ON p.TenantId = @TenantId AND p.Code = r.ParentCode AND p.IsDeleted = 0
    WHERE NOT EXISTS (SELECT 1 FROM #Row AS f WHERE f.Code = r.ParentCode);
    UPDATE #Row SET Depth = 1 WHERE ParentCode IS NULL;

    UPDATE r SET Error = N'Parent code ' + r.ParentCode + N' was not found.'
    FROM #Row AS r
    WHERE r.Error IS NULL AND r.ParentCode IS NOT NULL AND r.ParentId IS NULL
      AND NOT EXISTS (SELECT 1 FROM #Row AS f WHERE f.Code = r.ParentCode);

    UPDATE r SET Error = N'Moving an existing location to another parent is done on the edit screen.'
    FROM #Row AS r
    WHERE r.Error IS NULL AND r.ExistingId IS NOT NULL
      AND ISNULL(r.ExistingParentId, -1) <> ISNULL(COALESCE(r.ParentId, (SELECT x.LocationId FROM Core.Location AS x WHERE x.TenantId = @TenantId AND x.Code = r.ParentCode AND x.IsDeleted = 0)), -1);

    -- Parents inside the file: settle depth level by level (at most 10).
    DECLARE @Pass INT = 0;
    WHILE @Pass < 10
    BEGIN
        UPDATE c SET Depth = p.Depth + 1
        FROM #Row AS c JOIN #Row AS p ON p.Code = c.ParentCode
        WHERE c.Depth IS NULL AND p.Depth IS NOT NULL AND p.Error IS NULL;
        IF @@ROWCOUNT = 0 BREAK;
        SET @Pass += 1;
    END;
    UPDATE #Row SET Error = N'The parent chain loops back on itself or has a problem.' WHERE Error IS NULL AND Depth IS NULL;
    UPDATE #Row SET Error = N'The tree can be at most 10 levels deep.' WHERE Error IS NULL AND Depth > 10;
    UPDATE r SET Error = N'Its parent row has a problem.'
    FROM #Row AS r JOIN #Row AS p ON p.Code = r.ParentCode
    WHERE r.Error IS NULL AND p.Error IS NOT NULL;

    SELECT RowNo, Code, Error AS Message FROM #Row WHERE Error IS NOT NULL ORDER BY RowNo;

    DECLARE @Inserted INT = (SELECT COUNT(*) FROM #Row WHERE ExistingId IS NULL);
    DECLARE @Updated INT = (SELECT COUNT(*) FROM #Row WHERE ExistingId IS NOT NULL);
    IF @ValidateOnly = 1 OR EXISTS (SELECT 1 FROM #Row WHERE Error IS NOT NULL)
    BEGIN
        SELECT @Inserted AS Inserted, @Updated AS Updated, CAST(0 AS BIT) AS Saved;
        RETURN;
    END;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    BEGIN TRANSACTION;

    UPDATE x SET Name = r.Name, LocationType = ISNULL(r.LocationType, x.LocationType), Address = ISNULL(r.Address, x.Address), ModifiedBy = @UserId, ModifiedAt = @Now
    FROM Core.Location AS x JOIN #Row AS r ON r.ExistingId = x.LocationId;

    INSERT INTO Core.Location (TenantId, ParentLocationId, Code, Name, LocationType, Address, IsActive, Depth, CreatedBy, CreatedAt)
    SELECT @TenantId, r.ParentId, r.Code, r.Name, ISNULL(r.LocationType, N'Site'), r.Address, 1, r.Depth, @UserId, @Now
    FROM #Row AS r WHERE r.ExistingId IS NULL;

    -- Link rows whose parent was added in this import.
    UPDATE c SET ParentLocationId = p.LocationId
    FROM Core.Location AS c
    JOIN #Row AS r ON r.Code = c.Code AND r.ExistingId IS NULL AND r.ParentId IS NULL AND r.ParentCode IS NOT NULL
    JOIN Core.Location AS p ON p.TenantId = @TenantId AND p.Code = r.ParentCode AND p.IsDeleted = 0
    WHERE c.TenantId = @TenantId;

    DECLARE @Summary NVARCHAR(MAX) = (SELECT @Inserted AS inserted, @Updated AS updated FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    DECLARE @EntityId NVARCHAR(64) = N'import ' + CONVERT(NVARCHAR(30), @Now, 126);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Platform', @EntityType = N'LocationImport', @EntityId = @EntityId, @Action = 'Create',
        @NewValues = @Summary, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;

    SELECT @Inserted AS Inserted, @Updated AS Updated, CAST(1 AS BIT) AS Saved;
END;
GO
