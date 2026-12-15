/*
  Creates or updates a location by code. Guards: the parent must exist and be active (for an active location); no cycles;
  at most 10 levels including everything below a moved location; a location with active children cannot be deactivated.
  Depth is kept for the location and everything below it. @ExpectedRowVer guards against overwriting someone else's change.
  Returns Created (bit).
*/
CREATE OR ALTER PROCEDURE Core.usp_Location_Save
    @Code             NVARCHAR(50),
    @Name             NVARCHAR(200),
    @ParentCode       NVARCHAR(50) = NULL,
    @OrganizationCode NVARCHAR(50) = NULL,
    @LocationType    NVARCHAR(30) = N'Site',
    @Address         NVARCHAR(500) = NULL,
    @IsActive         BIT = 1,
    @ExtraJson        NVARCHAR(MAX) = NULL,
    @ExpectedRowVer   BINARY(8) = NULL,
    @TenantId         INT,
    @UserId           BIGINT,
    @CorrelationId    VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    SET XACT_ABORT ON;
    IF @LocationType NOT IN (N'Country', N'State', N'District', N'SubDistrict', N'City', N'Town', N'Village', N'Site', N'Building', N'Floor', N'Room', N'Area')
        THROW 50307, 'INVALID_LOCATION_TYPE|Location type must be Country, State, District, SubDistrict, City, Town, Village, Site, Building, Floor, Room or Area.', 1;
    IF @ExtraJson IS NOT NULL AND (ISJSON(@ExtraJson) = 0 OR LEFT(LTRIM(@ExtraJson), 1) <> N'{')
        THROW 50308, 'INVALID_EXTRA_FIELDS|Extra fields must be a JSON object.', 1;
    IF @ParentCode = @Code
        THROW 50303, 'TREE_CYCLE|A location cannot be inside itself or anything below it.', 1;

    DECLARE @OrganizationId INT = NULL;
    IF @OrganizationCode IS NOT NULL
    BEGIN
        SET @OrganizationId = (SELECT OrganizationId FROM Core.Organization WHERE TenantId = @TenantId AND Code = @OrganizationCode AND IsDeleted = 0);
        IF @OrganizationId IS NULL THROW 50302, 'UNKNOWN_ORGANIZATION|The organisation does not exist.', 1;
    END;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    BEGIN TRANSACTION;

    DECLARE @Id INT, @RowVer BINARY(8), @OldDepth TINYINT, @OldParentId INT;
    SELECT @Id = LocationId, @RowVer = RowVer, @OldDepth = Depth, @OldParentId = ParentLocationId
    FROM Core.Location WITH (UPDLOCK, HOLDLOCK)
    WHERE TenantId = @TenantId AND Code = @Code AND IsDeleted = 0;

    IF @Id IS NOT NULL AND @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52300, 'LOCATION_CHANGED|Someone else changed this location. Reload and try again.', 1;

    DECLARE @ParentId INT = NULL, @ParentDepth TINYINT = 0, @ParentActive BIT = 1;
    IF @ParentCode IS NOT NULL
    BEGIN
        SELECT @ParentId = LocationId, @ParentDepth = Depth, @ParentActive = IsActive
        FROM Core.Location WHERE TenantId = @TenantId AND Code = @ParentCode AND IsDeleted = 0;
        IF @ParentId IS NULL THROW 50301, 'UNKNOWN_PARENT|The parent location does not exist.', 1;
        IF @IsActive = 1 AND @ParentActive = 0
            THROW 52302, 'PARENT_INACTIVE|The parent location is inactive. Activate it first.', 1;
    END;

    DECLARE @NewDepth INT = @ParentDepth + 1, @Below INT = 0;
    IF @Id IS NOT NULL
    BEGIN
        -- Cycle: the new parent must not be this location or anything below it.
        WITH Up AS (
            SELECT LocationId AS NodeId, ParentLocationId AS NextId, 0 AS Lvl FROM Core.Location WHERE LocationId = @ParentId
            UNION ALL
            SELECT p.LocationId, p.ParentLocationId, u.Lvl + 1 FROM Up AS u JOIN Core.Location AS p ON p.LocationId = u.NextId WHERE u.Lvl < 11
        )
        SELECT @Below = CASE WHEN EXISTS (SELECT 1 FROM Up WHERE NodeId = @Id) THEN -1 ELSE 0 END
        OPTION (MAXRECURSION 12);
        IF @Below = -1
            THROW 50303, 'TREE_CYCLE|A location cannot be inside itself or anything below it.', 1;

        -- How many levels sit below this location, so a move cannot push them past level 10.
        WITH Down AS (
            SELECT LocationId AS NodeId, 0 AS Rel FROM Core.Location WHERE LocationId = @Id
            UNION ALL
            SELECT c.LocationId, d.Rel + 1 FROM Down AS d JOIN Core.Location AS c ON c.ParentLocationId = d.NodeId AND c.TenantId = @TenantId AND c.IsDeleted = 0
            WHERE d.Rel < 10
        )
        SELECT @Below = MAX(Rel) FROM Down OPTION (MAXRECURSION 11);

        IF @IsActive = 0 AND EXISTS (SELECT 1 FROM Core.Location WHERE TenantId = @TenantId AND ParentLocationId = @Id AND IsActive = 1 AND IsDeleted = 0)
            THROW 52301, 'HAS_ACTIVE_CHILDREN|Deactivate or move the locations inside it first.', 1;
    END;

    IF @NewDepth + @Below > 10
        THROW 50304, 'TREE_TOO_DEEP|The tree can be at most 10 levels deep.', 1;

    DECLARE @Old NVARCHAR(MAX) = NULL, @Created BIT = 0;
    IF @Id IS NULL
    BEGIN
        SET @Created = 1;
        INSERT INTO Core.Location (TenantId, OrganizationId, ParentLocationId, Code, Name, LocationType, Address, IsActive, Depth, ExtraJson, CreatedBy, CreatedAt)
        VALUES (@TenantId, @OrganizationId, @ParentId, @Code, @Name, @LocationType, @Address, @IsActive, @NewDepth, @ExtraJson, @UserId, @Now);
        SET @Id = SCOPE_IDENTITY();
    END
    ELSE
    BEGIN
        SET @Old = (SELECT x.Name AS name, p.Code AS parent, o.Code AS organization, x.LocationType AS type, x.Address AS address, x.IsActive AS isActive, JSON_QUERY(x.ExtraJson) AS extra
                    FROM Core.Location AS x LEFT JOIN Core.Location AS p ON p.LocationId = x.ParentLocationId LEFT JOIN Core.Organization AS o ON o.OrganizationId = x.OrganizationId
                    WHERE x.LocationId = @Id FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
        UPDATE Core.Location
        SET Name = @Name, ParentLocationId = @ParentId, OrganizationId = @OrganizationId, LocationType = @LocationType, Address = @Address, IsActive = @IsActive,
            Depth = @NewDepth, ExtraJson = @ExtraJson, ModifiedBy = @UserId, ModifiedAt = @Now
        WHERE LocationId = @Id;

        IF @NewDepth <> @OldDepth AND @Below > 0
        BEGIN
            WITH Down AS (
                SELECT c.LocationId AS NodeId, 1 AS Rel FROM Core.Location AS c WHERE c.TenantId = @TenantId AND c.ParentLocationId = @Id
                UNION ALL
                SELECT c.LocationId, d.Rel + 1 FROM Down AS d JOIN Core.Location AS c ON c.ParentLocationId = d.NodeId AND c.TenantId = @TenantId
                WHERE d.Rel < 10
            )
            UPDATE x SET Depth = @NewDepth + d.Rel, ModifiedBy = @UserId, ModifiedAt = @Now
            FROM Core.Location AS x JOIN Down AS d ON d.NodeId = x.LocationId
            OPTION (MAXRECURSION 11);
        END;
    END;

    DECLARE @New NVARCHAR(MAX) = (
        SELECT x.Name AS name, p.Code AS parent, o.Code AS organization, x.LocationType AS type, x.Address AS address, x.IsActive AS isActive, JSON_QUERY(x.ExtraJson) AS extra
        FROM Core.Location AS x LEFT JOIN Core.Location AS p ON p.LocationId = x.ParentLocationId LEFT JOIN Core.Organization AS o ON o.OrganizationId = x.OrganizationId
        WHERE x.LocationId = @Id FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    DECLARE @Action VARCHAR(20) = CASE WHEN @Created = 1 THEN 'Create' ELSE 'Update' END;
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Platform', @EntityType = N'Location', @EntityId = @Code, @Action = @Action,
        @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;

    SELECT @Created AS Created;
END;
GO
