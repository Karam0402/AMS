/*
  One lifecycle step for an asset, recorded in Asset.AssetMovement and the business audit.
    Allocate      In store -> Allocated, to a user and/or department/location
    Return        Allocated -> In store; the assignment is cleared
    Transfer      In store or Allocated: new location, department and/or user; status unchanged
    StatusChange  In store -> In repair | Retired | Lost;  Allocated -> In repair | Lost;
                  In repair -> In store | Allocated (if still assigned);  Retired | Lost -> In store
    Dispose       In store | In repair | Retired | Lost -> Disposed (final), with method and value
  StatusId (the organisation's status shown on screen) follows the new lifecycle state, or is @ToStatusCode
  ("Transfer status") when given: that status must be of the type the new lifecycle state belongs to
  (Allocated -> an allotted status; In store / In repair -> an unallotted one).
  @VendorCode and @CcUserNames (a JSON array of user names, "Person CC") are kept on the movement. The CC people
  with an email address are sent a notice: one Core.OutboxMessage (Asset.MovementCc.Email) is queued in the same
  transaction for the mail sender to deliver.
  The same rules are mirrored in Ams.Asset.Domain.AssetLifecycle for messages and the UI.
  @Quiet = 1 returns no result set; Asset.usp_Asset_MoveBulk calls this once per asset that way.
*/
CREATE OR ALTER PROCEDURE Asset.usp_Asset_Move
    @AssetTag         NVARCHAR(60),
    @Action           VARCHAR(20),
    @ToUserName       NVARCHAR(100) = NULL,
    @ToLocationCode   NVARCHAR(50) = NULL,
    @ToDepartmentCode NVARCHAR(50) = NULL,
    @ToStatus         VARCHAR(20) = NULL,
    @Condition        VARCHAR(20) = NULL,
    @EffectiveDate    DATE = NULL,
    @Remarks          NVARCHAR(500) = NULL,
    @DisposalMethod   VARCHAR(20) = NULL,
    @DisposalValue    DECIMAL(18,2) = NULL,
    @ToStatusCode     NVARCHAR(50) = NULL,
    @VendorCode       NVARCHAR(50) = NULL,
    @CcUserNames      NVARCHAR(MAX) = NULL,
    @ExpectedRowVer   BINARY(8) = NULL,
    @Quiet            BIT = 0,
    @TenantId         INT,
    @UserId           BIGINT,
    @CorrelationId    VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @Action NOT IN ('Allocate', 'Return', 'Transfer', 'StatusChange', 'Dispose')
        THROW 50420, 'INVALID_ACTION|Action must be Allocate, Return, Transfer, StatusChange or Dispose.', 1;
    SET @EffectiveDate = ISNULL(@EffectiveDate, CAST(SYSUTCDATETIME() AS DATE));
    IF @EffectiveDate > DATEADD(DAY, 1, CAST(SYSUTCDATETIME() AS DATE))
        THROW 50421, 'FUTURE_DATE|The effective date cannot be in the future.', 1;

    DECLARE @ToUserId BIGINT = NULL, @ToLocationId INT = NULL, @ToDepartmentId INT = NULL;
    IF @ToUserName IS NOT NULL
    BEGIN
        SET @ToUserId = (SELECT UserId FROM Security.UserAccount WHERE TenantId = @TenantId AND NormalizedUserName = UPPER(@ToUserName) AND IsActive = 1);
        IF @ToUserId IS NULL THROW 50422, 'UNKNOWN_USER|The user does not exist or is inactive.', 1;
    END;
    IF @ToLocationCode IS NOT NULL
    BEGIN
        SET @ToLocationId = (SELECT LocationId FROM Core.Location WHERE TenantId = @TenantId AND Code = @ToLocationCode AND IsDeleted = 0 AND IsActive = 1);
        IF @ToLocationId IS NULL THROW 50413, 'UNKNOWN_LOCATION|The location does not exist or is inactive.', 1;
    END;
    IF @ToDepartmentCode IS NOT NULL
    BEGIN
        SET @ToDepartmentId = (SELECT DepartmentId FROM Core.Department WHERE TenantId = @TenantId AND Code = @ToDepartmentCode AND IsDeleted = 0 AND IsActive = 1);
        IF @ToDepartmentId IS NULL THROW 50414, 'UNKNOWN_DEPARTMENT|The department does not exist or is inactive.', 1;
    END;
    EXEC Core.usp_Condition_Check @Condition = @Condition, @TenantId = @TenantId, @UserId = @UserId;

    DECLARE @ToStatusId INT = NULL, @ToStatusTypeId TINYINT = NULL, @VendorId INT = NULL;
    IF @ToStatusCode IS NOT NULL
    BEGIN
        SELECT @ToStatusId = StatusId, @ToStatusTypeId = StatusTypeId FROM Core.Status WHERE TenantId = @TenantId AND Code = @ToStatusCode AND IsActive = 1;
        IF @ToStatusId IS NULL THROW 50440, 'UNKNOWN_STATUS|The transfer status does not exist or is inactive.', 1;
    END;
    IF @VendorCode IS NOT NULL
    BEGIN
        SET @VendorId = (SELECT VendorId FROM Core.Vendor WHERE TenantId = @TenantId AND Code = @VendorCode AND IsActive = 1);
        IF @VendorId IS NULL THROW 50441, 'UNKNOWN_VENDOR|The vendor does not exist or is inactive.', 1;
    END;
    DECLARE @Cc TABLE (UserId BIGINT PRIMARY KEY, UserName NVARCHAR(100), DisplayName NVARCHAR(200), Email NVARCHAR(256));
    DECLARE @CcJson NVARCHAR(MAX) = NULL;
    IF @CcUserNames IS NOT NULL
    BEGIN
        IF ISJSON(@CcUserNames) <> 1 THROW 50442, 'UNKNOWN_CC_USER|Person CC must be a list of user names.', 1;
        DECLARE @Wanted TABLE (Name NVARCHAR(100) PRIMARY KEY);
        INSERT INTO @Wanted (Name) SELECT DISTINCT UPPER(CAST(j.value AS NVARCHAR(100))) FROM OPENJSON(@CcUserNames) j WHERE j.value IS NOT NULL;
        INSERT INTO @Cc (UserId, UserName, DisplayName, Email)
        SELECT u.UserId, u.UserName, u.DisplayName, u.Email
        FROM Security.UserAccount u JOIN @Wanted w ON w.Name = u.NormalizedUserName
        WHERE u.TenantId = @TenantId AND u.IsActive = 1;
        IF (SELECT COUNT(*) FROM @Cc) <> (SELECT COUNT(*) FROM @Wanted)
            THROW 50442, 'UNKNOWN_CC_USER|A person in CC does not exist or is inactive.', 1;
        IF (SELECT COUNT(*) FROM @Cc) > 20 THROW 50443, 'TOO_MANY_CC|Person CC can have at most 20 people.', 1;
        IF EXISTS (SELECT 1 FROM @Cc)
            SET @CcJson = (SELECT N'[' + STRING_AGG(N'"' + STRING_ESCAPE(UserName, 'json') + N'"', N',') + N']' FROM @Cc);
    END;

    BEGIN TRANSACTION;
    DECLARE @Id BIGINT, @RowVer BINARY(8), @Status VARCHAR(20), @LocationId INT, @DepartmentId INT, @AssignedUserId BIGINT;
    SELECT @Id = AssetId, @RowVer = RowVer, @Status = Status, @LocationId = LocationId, @DepartmentId = DepartmentId, @AssignedUserId = AssignedUserId
    FROM Asset.Asset WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND AssetTag = @AssetTag AND IsDeleted = 0;
    IF @Id IS NULL THROW 51401, 'ASSET_NOT_FOUND|The asset does not exist.', 1;
    IF @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52406, 'ASSET_CHANGED|Someone else changed this asset. Reload and try again.', 1;
    IF @Status = 'Disposed' THROW 52407, 'ASSET_DISPOSED|A disposed asset cannot be changed.', 1;

    DECLARE @NewStatus VARCHAR(20) = @Status, @NewLocation INT = @LocationId, @NewDepartment INT = @DepartmentId, @NewUser BIGINT = @AssignedUserId;

    IF @Action = 'Allocate'
    BEGIN
        IF @Status <> 'InStore' THROW 52410, 'INVALID_TRANSITION|Only an asset in store can be allocated. Use Transfer to move an allocated asset.', 1;
        IF @ToUserId IS NULL AND @ToDepartmentId IS NULL AND @ToLocationId IS NULL
            THROW 50424, 'ALLOCATION_TARGET_REQUIRED|Choose a user, department or location to allocate to.', 1;
        SELECT @NewStatus = 'Allocated', @NewUser = @ToUserId,
               @NewLocation = ISNULL(@ToLocationId, @LocationId), @NewDepartment = ISNULL(@ToDepartmentId, @DepartmentId);
    END
    ELSE IF @Action = 'Return'
    BEGIN
        IF @Status <> 'Allocated' THROW 52410, 'INVALID_TRANSITION|Only an allocated asset can be returned.', 1;
        SELECT @NewStatus = 'InStore', @NewUser = NULL, @NewLocation = ISNULL(@ToLocationId, @LocationId), @NewDepartment = ISNULL(@ToDepartmentId, @DepartmentId);
    END
    ELSE IF @Action = 'Transfer'
    BEGIN
        IF @Status NOT IN ('InStore', 'Allocated') THROW 52410, 'INVALID_TRANSITION|Only an asset in store or allocated can be transferred.', 1;
        IF @ToUserId IS NOT NULL AND @Status <> 'Allocated' THROW 52411, 'NOT_ALLOCATED|Allocate the asset before transferring it to a user.', 1;
        SELECT @NewLocation = ISNULL(@ToLocationId, @LocationId), @NewDepartment = ISNULL(@ToDepartmentId, @DepartmentId), @NewUser = ISNULL(@ToUserId, @AssignedUserId);
        IF ISNULL(@NewLocation, -1) = ISNULL(@LocationId, -1) AND ISNULL(@NewDepartment, -1) = ISNULL(@DepartmentId, -1) AND ISNULL(@NewUser, -1) = ISNULL(@AssignedUserId, -1)
           AND (@ToStatusId IS NULL OR @ToStatusId = (SELECT StatusId FROM Asset.Asset WHERE AssetId = @Id))
            THROW 50425, 'NOTHING_TO_TRANSFER|Choose a different location, department or user.', 1;
    END
    ELSE IF @Action = 'StatusChange'
    BEGIN
        IF NOT ((@Status = 'InStore' AND @ToStatus IN ('InRepair', 'Retired', 'Lost'))
             OR (@Status = 'Allocated' AND @ToStatus IN ('InRepair', 'Lost'))
             OR (@Status = 'InRepair' AND (@ToStatus = 'InStore' OR (@ToStatus = 'Allocated' AND @AssignedUserId IS NOT NULL)))
             OR (@Status IN ('Retired', 'Lost') AND @ToStatus = 'InStore'))
            THROW 52410, 'INVALID_TRANSITION|This status change is not allowed from the current status.', 1;
        SET @NewStatus = @ToStatus;
        IF @ToStatus IN ('InStore', 'Retired') SET @NewUser = NULL;
    END
    ELSE
    BEGIN
        IF @Status NOT IN ('InStore', 'InRepair', 'Retired', 'Lost') THROW 52410, 'INVALID_TRANSITION|Return the asset before disposing of it.', 1;
        IF @DisposalMethod IS NULL OR @DisposalMethod NOT IN ('Sold', 'Scrapped', 'Donated', 'WrittenOff', 'Returned')
            THROW 50426, 'DISPOSAL_METHOD_REQUIRED|Choose how the asset was disposed of: Sold, Scrapped, Donated, WrittenOff or Returned.', 1;
        IF @DisposalValue IS NOT NULL AND @DisposalValue < 0 THROW 50427, 'INVALID_DISPOSAL_VALUE|The disposal value cannot be negative.', 1;
        SELECT @NewStatus = 'Disposed', @NewUser = NULL;
    END;

    IF @ToStatusId IS NOT NULL AND @ToStatusTypeId <> CASE WHEN @NewStatus = 'Allocated' THEN 1 WHEN @NewStatus IN ('InStore', 'InRepair') THEN 2 ELSE 3 END
        THROW 50444, 'STATUS_TYPE_MISMATCH|Choose a transfer status that fits the move: an allotted status when the asset is with a person, otherwise an unallotted one.', 1;

    UPDATE Asset.Asset
    SET Status = @NewStatus,
        StatusId = CASE WHEN @ToStatusId IS NOT NULL THEN @ToStatusId
                        WHEN @NewStatus <> @Status OR StatusId IS NULL THEN Asset.fn_StatusOfLifecycle(@TenantId, @NewStatus) ELSE StatusId END,
        LocationId = @NewLocation, DepartmentId = @NewDepartment, AssignedUserId = @NewUser,
        AssignedAt = CASE WHEN @NewUser IS NULL THEN NULL WHEN ISNULL(@NewUser, -1) <> ISNULL(@AssignedUserId, -1) THEN SYSUTCDATETIME() ELSE AssignedAt END,
        Condition = ISNULL(@Condition, Condition),
        DisposedAt = CASE WHEN @Action = 'Dispose' THEN @EffectiveDate ELSE DisposedAt END,
        DisposalMethod = CASE WHEN @Action = 'Dispose' THEN @DisposalMethod ELSE DisposalMethod END,
        DisposalValue = CASE WHEN @Action = 'Dispose' THEN @DisposalValue ELSE DisposalValue END,
        ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
    WHERE AssetId = @Id;

    INSERT INTO Asset.AssetMovement (TenantId, AssetId, MovementType, EffectiveDate, FromStatus, ToStatus, FromLocationId, ToLocationId,
                                     FromDepartmentId, ToDepartmentId, FromUserId, ToUserId, Remarks, StatusId, VendorId, CcUsers, CreatedBy, CorrelationId)
    VALUES (@TenantId, @Id, @Action, @EffectiveDate, @Status, @NewStatus, @LocationId, @NewLocation, @DepartmentId, @NewDepartment,
            @AssignedUserId, @NewUser, @Remarks, @ToStatusId, @VendorId, @CcJson, @UserId, @CorrelationId);
    DECLARE @MovementId BIGINT = SCOPE_IDENTITY();

    IF EXISTS (SELECT 1 FROM @Cc WHERE Email IS NOT NULL)
        INSERT INTO Core.OutboxMessage (TenantId, Module, EventType, Payload, CorrelationId)
        SELECT @TenantId, N'Asset', N'Asset.MovementCc.Email',
               (SELECT @MovementId AS movementId, @AssetTag AS assetTag, a.Name AS assetName, @Action AS action, @EffectiveDate AS effectiveDate,
                       tu.DisplayName AS toUser, tl.Name AS toLocation, td.Name AS toDepartment, st.Name AS status, v.Name AS vendor,
                       @Remarks AS remarks, mb.DisplayName AS movedBy,
                       JSON_QUERY((SELECT c.UserName AS userName, c.DisplayName AS displayName, c.Email AS email FROM @Cc c WHERE c.Email IS NOT NULL FOR JSON PATH)) AS recipients
                FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
               @CorrelationId
        FROM Asset.Asset a
        LEFT JOIN Security.UserAccount tu ON tu.UserId = @NewUser
        LEFT JOIN Core.Location tl ON tl.LocationId = @NewLocation
        LEFT JOIN Core.Department td ON td.DepartmentId = @NewDepartment
        LEFT JOIN Core.Status st ON st.StatusId = a.StatusId
        LEFT JOIN Core.Vendor v ON v.VendorId = @VendorId
        LEFT JOIN Security.UserAccount mb ON mb.UserId = @UserId
        WHERE a.AssetId = @Id;

    DECLARE @Old NVARCHAR(MAX) = (SELECT @Status AS status, @LocationId AS locationId, @DepartmentId AS departmentId, @AssignedUserId AS assignedUserId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    DECLARE @New NVARCHAR(MAX) = (SELECT @NewStatus AS status, @NewLocation AS locationId, @NewDepartment AS departmentId, @NewUser AS assignedUserId,
        @Action AS action, @Remarks AS remarks, @ToStatusCode AS statusCode, @VendorCode AS vendorCode, JSON_QUERY(@CcJson) AS ccUsers,
        @DisposalMethod AS disposalMethod, @DisposalValue AS disposalValue FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Asset', @EntityType = N'Asset', @EntityId = @AssetTag, @Action = 'StatusChange',
         @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    IF @Quiet = 0 SELECT @NewStatus AS Status;
END;
GO
