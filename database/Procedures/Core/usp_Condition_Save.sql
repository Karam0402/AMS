/* Creates or updates a condition by code. Returns Created. */
CREATE OR ALTER PROCEDURE Core.usp_Condition_Save
    @Code            VARCHAR(20),
    @Name            NVARCHAR(100),
    @Description     NVARCHAR(500) = NULL,
    @IsDamaged       BIT = 0,
    @SortOrder       INT = 0,
    @IsActive        BIT = 1,
    @ExpectedRowVer  BINARY(8) = NULL,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    EXEC Core.usp_Condition_EnsureDefaults @TenantId = @TenantId, @UserId = @UserId;

    BEGIN TRANSACTION;
    DECLARE @Id INT, @RowVer BINARY(8), @Old NVARCHAR(MAX);
    SELECT @Id = ConditionId, @RowVer = RowVer,
           @Old = (SELECT Name AS name, Description AS description, IsDamaged AS isDamaged, SortOrder AS sortOrder, IsActive AS isActive
                   FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES)
    FROM Core.Condition WITH (UPDLOCK, HOLDLOCK)
    WHERE TenantId = @TenantId AND Code = @Code;
    IF @Id IS NOT NULL AND @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52473, 'CONDITION_CHANGED|Someone else changed this condition. Reload and try again.', 1;

    DECLARE @Created BIT = 0, @Action VARCHAR(20) = 'Update';
    IF @Id IS NULL
    BEGIN
        INSERT INTO Core.Condition (TenantId, Code, Name, Description, IsDamaged, SortOrder, IsActive, CreatedBy)
        VALUES (@TenantId, @Code, @Name, @Description, @IsDamaged, @SortOrder, @IsActive, @UserId);
        SET @Created = 1; SET @Action = 'Create'; SET @Old = NULL;
    END
    ELSE
        UPDATE Core.Condition
        SET Name = @Name, Description = @Description, IsDamaged = @IsDamaged, SortOrder = @SortOrder, IsActive = @IsActive,
            ModifiedBy = @UserId, ModifiedAt = SYSUTCDATETIME()
        WHERE ConditionId = @Id;

    DECLARE @New NVARCHAR(MAX) = (SELECT @Name AS name, @Description AS description, @IsDamaged AS isDamaged, @SortOrder AS sortOrder, @IsActive AS isActive
        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Platform', @EntityType = N'Condition', @EntityId = @Code, @Action = @Action,
         @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;
    SELECT @Created AS Created;
END;
GO
