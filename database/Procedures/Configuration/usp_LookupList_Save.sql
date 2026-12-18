/*
  Creates or replaces a dropdown list. @ItemsJson: [{"code","label","sortOrder","isActive"}].
  Items missing from @ItemsJson are deactivated, never deleted, because saved records may still use them.
*/
CREATE OR ALTER PROCEDURE Configuration.usp_LookupList_Save
    @ListCode       NVARCHAR(50),
    @Name           NVARCHAR(200),
    @IsActive       BIT = 1,
    @ItemsJson      NVARCHAR(MAX),
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @ListCode LIKE N'SYS[_]%'
        THROW 50022, 'RESERVED_LIST_CODE|Lists starting with SYS_ are master data. Change them on their own master screen.', 1;
    IF ISJSON(@ItemsJson) = 0
        THROW 50021, 'INVALID_ITEMS|The list items are not valid JSON.', 1;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    DECLARE @Action VARCHAR(20) = 'Update';
    BEGIN TRANSACTION;

    DECLARE @ListId INT = (SELECT LookupListId FROM Configuration.LookupList WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND Code = @ListCode);
    DECLARE @Old NVARCHAR(MAX) = NULL;
    IF @ListId IS NULL
    BEGIN
        SET @Action = 'Create';
        INSERT INTO Configuration.LookupList (TenantId, Code, Name, IsActive, CreatedBy) VALUES (@TenantId, @ListCode, @Name, @IsActive, @UserId);
        SET @ListId = SCOPE_IDENTITY();
    END
    ELSE
    BEGIN
        SET @Old = (SELECT l.Name AS name, l.IsActive AS isActive,
                           (SELECT i.Code AS code, i.Label AS label, i.SortOrder AS sortOrder, i.IsActive AS isActive
                            FROM Configuration.LookupItem AS i WHERE i.LookupListId = l.LookupListId ORDER BY i.SortOrder, i.Code FOR JSON PATH) AS items
                    FROM Configuration.LookupList AS l WHERE l.LookupListId = @ListId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
        UPDATE Configuration.LookupList SET Name = @Name, IsActive = @IsActive, ModifiedBy = @UserId, ModifiedAt = @Now WHERE LookupListId = @ListId;
    END;

    MERGE Configuration.LookupItem AS target
    USING (SELECT j.code, j.label, ISNULL(j.sortOrder, 0) AS sortOrder, ISNULL(j.isActive, 1) AS isActive
           FROM OPENJSON(@ItemsJson) WITH (code NVARCHAR(50) '$.code', label NVARCHAR(200) '$.label', sortOrder INT '$.sortOrder', isActive BIT '$.isActive') AS j) AS source
    ON target.LookupListId = @ListId AND target.Code = source.code
    WHEN MATCHED THEN UPDATE SET Label = source.label, SortOrder = source.sortOrder, IsActive = source.isActive
    WHEN NOT MATCHED BY TARGET THEN INSERT (TenantId, LookupListId, Code, Label, SortOrder, IsActive)
        VALUES (@TenantId, @ListId, source.code, source.label, source.sortOrder, source.isActive);

    UPDATE Configuration.LookupItem SET IsActive = 0
    WHERE LookupListId = @ListId
      AND Code NOT IN (SELECT j.code FROM OPENJSON(@ItemsJson) WITH (code NVARCHAR(50) '$.code') AS j);

    DECLARE @New NVARCHAR(MAX) = (SELECT @Name AS name, @IsActive AS isActive, JSON_QUERY(@ItemsJson) AS items FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    EXEC Logging.usp_BusinessAudit_Insert @Module = N'Configuration', @EntityType = N'LookupList', @EntityId = @ListCode, @Action = @Action,
        @OldValues = @Old, @NewValues = @New, @TenantId = @TenantId, @UserId = @UserId, @CorrelationId = @CorrelationId;

    COMMIT;
END;
GO
