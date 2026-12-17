/*
  Creates or updates a status by code. @CategoryCodesJson: JSON array of category codes the status is limited to
  ([] or NULL: every category). Statuses are deactivated, never deleted. Returns Created.
*/
CREATE OR ALTER PROCEDURE Core.usp_Status_Save
    @Code              NVARCHAR(50),
    @Name              NVARCHAR(100),
    @StatusTypeCode    VARCHAR(20),
    @ParentCode        NVARCHAR(50) = NULL,
    @Description       NVARCHAR(500) = NULL,
    @SortOrder         INT = 0,
    @IsActive          BIT = 1,
    @CategoryCodesJson NVARCHAR(MAX) = NULL,
    @ExpectedRowVer    BINARY(8) = NULL,
    @TenantId          INT,
    @UserId            BIGINT,
    @CorrelationId     VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    DECLARE @TypeId TINYINT = (SELECT StatusTypeId FROM Core.StatusType WHERE Code = @StatusTypeCode);
    IF @TypeId IS NULL
        THROW 50310, 'UNKNOWN_STATUS_TYPE|Choose a status type: Allotted, Unallotted or Discarded.', 1;
    IF @CategoryCodesJson IS NOT NULL AND ISJSON(@CategoryCodesJson) = 0
        THROW 50311, 'INVALID_CATEGORIES|The categories are not valid.', 1;

    DECLARE @Wanted TABLE (Code NVARCHAR(50) PRIMARY KEY);
    INSERT INTO @Wanted (Code) SELECT DISTINCT j.value FROM OPENJSON(ISNULL(@CategoryCodesJson, N'[]')) AS j WHERE j.value <> N'';
    DECLARE @Unknown NVARCHAR(50) = (SELECT TOP (1) w.Code FROM @Wanted AS w
                                     WHERE NOT EXISTS (SELECT 1 FROM Core.Category AS c WHERE c.TenantId = @TenantId AND c.Code = w.Code));
    IF @Unknown IS NOT NULL
    BEGIN
        DECLARE @Msg NVARCHAR(300) = CONCAT(N'UNKNOWN_CATEGORY|Category ', @Unknown, N' does not exist.');
        THROW 50312, @Msg, 1;
    END;

    BEGIN TRANSACTION;
    EXEC Core.usp_Status_EnsureDefaults @TenantId = @TenantId, @UserId = @UserId;
    DECLARE @Id INT, @RowVer BINARY(8), @Old NVARCHAR(MAX);
    SELECT @Id = StatusId, @RowVer = RowVer FROM Core.Status WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND Code = @Code;
    IF @Id IS NOT NULL AND @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52310, 'STATUS_CHANGED|Someone else changed this status. Reload and try again.', 1;

    -- Parent: same organisation and status type, not this status or anything below it, at most 3 levels.
    DECLARE @ParentId INT = NULL;
    SET @ParentCode = NULLIF(LTRIM(RTRIM(@ParentCode)), N'');
    IF @ParentCode = @Code
        THROW 50313, 'STATUS_CYCLE|A status cannot be under itself.', 1;
    IF @ParentCode IS NOT NULL
    BEGIN
        DECLARE @ParentType TINYINT;
        SELECT @ParentId = StatusId, @ParentType = StatusTypeId FROM Core.Status WHERE TenantId = @TenantId AND Code = @ParentCode;
        IF @ParentId IS NULL
            THROW 50314, 'UNKNOWN_PARENT|The parent status does not exist.', 1;
        IF @ParentType <> @TypeId
            THROW 50315, 'PARENT_TYPE_MISMATCH|A status must have the same status type as its parent.', 1;

        DECLARE @Levels INT;
        WITH Up AS (SELECT StatusId, ParentStatusId, 1 AS Lvl FROM Core.Status WHERE StatusId = @ParentId
                    UNION ALL SELECT s.StatusId, s.ParentStatusId, u.Lvl + 1 FROM Core.Status s JOIN Up u ON s.StatusId = u.ParentStatusId WHERE u.Lvl < 10)
        SELECT @Levels = MAX(Lvl) + 1, @ParentId = CASE WHEN @Id IS NOT NULL AND EXISTS (SELECT 1 FROM Up WHERE StatusId = @Id) THEN -1 ELSE @ParentId END FROM Up;
        IF @ParentId = -1
            THROW 50313, 'STATUS_CYCLE|A status cannot be under itself or anything below it.', 1;
        DECLARE @Below INT = 0;
        IF @Id IS NOT NULL
            WITH Down AS (SELECT StatusId, 0 AS Lvl FROM Core.Status WHERE StatusId = @Id
                          UNION ALL SELECT s.StatusId, d.Lvl + 1 FROM Core.Status s JOIN Down d ON s.ParentStatusId = d.StatusId WHERE d.Lvl < 10)
            SELECT @Below = MAX(Lvl) FROM Down;
        IF @Levels + @Below > 3
            THROW 50316, 'STATUS_TOO_DEEP|Statuses can be at most 3 levels deep.', 1;
    END;
    -- A status with children keeps their type: its type can only change while it has none.
    IF @Id IS NOT NULL AND EXISTS (SELECT 1 FROM Core.Status WHERE ParentStatusId = @Id AND StatusTypeId <> @TypeId)
        THROW 50315, 'PARENT_TYPE_MISMATCH|This status has sub-statuses of another type. Change them first.', 1;

    DECLARE @Created BIT = 0, @Action VARCHAR(20) = 'Update';
    IF @Id IS NULL
    BEGIN
        INSERT INTO Core.Status (TenantId, Code, Name, StatusTypeId, ParentStatusId, Description, SortOrder, IsActive, CreatedBy)
        VALUES (@TenantId, @Code, @Name, @TypeId, @ParentId, @Description, @SortOrder, @IsActive, @UserId);
        SET @Id = SCOPE_IDENTITY();
        SET @Created = 1; SET @Action = 'Create';
    END
    ELSE
    BEGIN
        SET @Old = (SELECT s.Name AS name, t.Code AS statusType, (SELECT p.Code FROM Core.Status p WHERE p.StatusId = s.ParentStatusId) AS parentCode, s.Description AS description, s.SortOrder AS sortOrder, s.IsActive AS isActive,
                           (SELECT c.Code FROM Core.StatusCategory sc JOIN Core.Category c ON c.CategoryId = sc.CategoryId WHERE sc.StatusId = s.StatusId FOR JSON PATH) AS categories
                    FROM Core.Status s JOIN Core.StatusType t ON t.StatusTypeId = s.StatusTypeId WHERE s.StatusId = @Id FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
        UPDATE Core.Status
        SET Name = @Name, StatusTypeId = @TypeId, ParentStatusId = @ParentId, Description = @Description, SortOrder = @SortOrder, IsActive = @IsActive,
            ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
        WHERE StatusId = @Id;
    END;

    DELETE FROM Core.StatusCategory
    WHERE StatusId = @Id AND CategoryId NOT IN (SELECT c.CategoryId FROM Core.Category c JOIN @Wanted w ON w.Code = c.Code WHERE c.TenantId = @TenantId);
    INSERT INTO Core.StatusCategory (TenantId, StatusId, CategoryId)
    SELECT @TenantId, @Id, c.CategoryId
    FROM Core.Category c JOIN @Wanted w ON w.Code = c.Code
    WHERE c.TenantId = @TenantId AND NOT EXISTS (SELECT 1 FROM Core.StatusCategory sc WHERE sc.StatusId = @Id AND sc.CategoryId = c.CategoryId);

    DECLARE @New NVARCHAR(MAX) = (SELECT @Name AS name, @StatusTypeCode AS statusType, @ParentCode AS parentCode, @Description AS description, @SortOrder AS sortOrder,
                                         @IsActive AS isActive, JSON_QUERY(ISNULL(@CategoryCodesJson, N'[]')) AS categories
                                  FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Platform', @EntityType = N'Status', @EntityId = @Code, @Action = @Action,
         @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT @Created AS Created;
END;
GO
