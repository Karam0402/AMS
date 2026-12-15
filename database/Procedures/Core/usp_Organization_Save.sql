/*
  Creates or updates an organisation by code. An organisation still used by active departments or locations
  cannot be deactivated. @ExpectedRowVer guards against overwriting someone else's change. Returns Created (bit).
*/
CREATE OR ALTER PROCEDURE Core.usp_Organization_Save
    @Code            NVARCHAR(50),
    @Name            NVARCHAR(200),
    @IsActive        BIT = 1,
    @ExtraJson       NVARCHAR(MAX) = NULL,
    @ExpectedRowVer  BINARY(8) = NULL,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    SET XACT_ABORT ON;
    IF @ExtraJson IS NOT NULL AND (ISJSON(@ExtraJson) = 0 OR LEFT(LTRIM(@ExtraJson), 1) <> N'{')
        THROW 50150, 'INVALID_EXTRA_FIELDS|Extra fields must be a JSON object.', 1;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    BEGIN TRANSACTION;
    DECLARE @Id INT, @RowVer BINARY(8);
    SELECT @Id = OrganizationId, @RowVer = RowVer FROM Core.Organization WITH (UPDLOCK, HOLDLOCK)
    WHERE TenantId = @TenantId AND Code = @Code AND IsDeleted = 0;

    IF @Id IS NOT NULL AND @ExpectedRowVer IS NOT NULL AND @ExpectedRowVer <> @RowVer
        THROW 52150, 'ORGANIZATION_CHANGED|Someone else changed this organisation. Reload and try again.', 1;
    IF @Id IS NOT NULL AND @IsActive = 0 AND (
        EXISTS (SELECT 1 FROM Core.Department WHERE OrganizationId = @Id AND IsActive = 1 AND IsDeleted = 0)
        OR EXISTS (SELECT 1 FROM Core.Location WHERE OrganizationId = @Id AND IsActive = 1 AND IsDeleted = 0))
        THROW 52151, 'ORGANIZATION_IN_USE|Active departments or locations belong to this organisation. Move or deactivate them first.', 1;

    DECLARE @Old NVARCHAR(MAX) = NULL, @Created BIT = 0;
    IF @Id IS NULL
    BEGIN
        SET @Created = 1;
        INSERT INTO Core.Organization (TenantId, Code, Name, IsActive, ExtraJson, CreatedBy, CreatedAt)
        VALUES (@TenantId, @Code, @Name, @IsActive, @ExtraJson, @UserId, @Now);
        SET @Id = SCOPE_IDENTITY();
    END
    ELSE
    BEGIN
        SET @Old = (SELECT Name AS name, IsActive AS isActive, JSON_QUERY(ExtraJson) AS extra FROM Core.Organization
                    WHERE OrganizationId = @Id FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
        UPDATE Core.Organization SET Name = @Name, IsActive = @IsActive, ExtraJson = @ExtraJson, ModifiedBy = @UserId, ModifiedAt = @Now
        WHERE OrganizationId = @Id;
    END;

    DECLARE @New NVARCHAR(MAX) = (SELECT Name AS name, IsActive AS isActive, JSON_QUERY(ExtraJson) AS extra FROM Core.Organization
                                  WHERE OrganizationId = @Id FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES);
    DECLARE @Action VARCHAR(20) = CASE WHEN @Created = 1 THEN 'Create' ELSE 'Update' END;
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Platform', @EntityType = N'Organization', @EntityId = @Code, @Action = @Action,
        @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;
    COMMIT;

    SELECT @Created AS Created;
END;
GO
