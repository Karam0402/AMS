/*
  One-off (owner login only, never granted to AmsAppRole): copies location records kept in a Form Builder form
  into Core.Location as top-level locations, skipping codes that already exist. Safe to run again.
  Example: EXEC Admin.usp_Location_CopyFromForm @TenantCode = N'DEMO', @FormCode = N'ASSET_REGISTER',
           @CodeField = N'Location_Code', @NameField = N'Location_Name';
*/
CREATE OR ALTER PROCEDURE Admin.usp_Location_CopyFromForm
    @TenantCode    NVARCHAR(50),
    @FormCode      NVARCHAR(30),
    @CodeField     NVARCHAR(100),
    @NameField     NVARCHAR(100),
    @LocationType  NVARCHAR(30) = N'Site'
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    DECLARE @TenantId INT = (SELECT TenantId FROM Core.Tenant WHERE Code = @TenantCode);
    IF @TenantId IS NULL THROW 51150, 'TENANT_NOT_FOUND|The tenant was not found.', 1;
    IF @CodeField LIKE N'%[^A-Za-z0-9_]%' OR @NameField LIKE N'%[^A-Za-z0-9_]%'
        THROW 50155, 'INVALID_FIELD|Field codes use letters, digits and underscore.', 1;

    EXEC sys.sp_set_session_context @key = N'TenantId', @value = @TenantId;
    DECLARE @FormId INT = (SELECT FormId FROM Configuration.Form WHERE TenantId = @TenantId AND Code = @FormCode);
    IF @FormId IS NULL THROW 51151, 'FORM_NOT_FOUND|The form was not found.', 1;

    DECLARE @CodePath NVARCHAR(110) = N'$.' + @CodeField, @NamePath NVARCHAR(110) = N'$.' + @NameField;

    SELECT LTRIM(RTRIM(JSON_VALUE(r.DataJson, @CodePath))) AS Code,
           LEFT(LTRIM(RTRIM(JSON_VALUE(r.DataJson, @NamePath))), 200) AS Name,
           ROW_NUMBER() OVER (PARTITION BY LTRIM(RTRIM(JSON_VALUE(r.DataJson, @CodePath))) ORDER BY r.RecordId) AS Rn
    INTO #Src
    FROM Data.FormRecord AS r
    WHERE r.TenantId = @TenantId AND r.FormId = @FormId AND r.IsDeleted = 0;

    DECLARE @Total INT = (SELECT COUNT(*) FROM #Src);
    DECLARE @Skipped INT = (SELECT COUNT(*) FROM #Src WHERE Code IS NULL OR Code = N'' OR Name IS NULL OR Name = N'' OR LEN(Code) > 50 OR Rn > 1);

    BEGIN TRANSACTION;
    INSERT INTO Core.Location (TenantId, Code, Name, LocationType, IsActive, Depth, CreatedAt)
    SELECT @TenantId, s.Code, s.Name, @LocationType, 1, 1, SYSUTCDATETIME()
    FROM #Src AS s
    WHERE s.Rn = 1 AND s.Code <> N'' AND s.Name <> N'' AND LEN(s.Code) <= 50
      AND NOT EXISTS (SELECT 1 FROM Core.Location AS l WHERE l.TenantId = @TenantId AND l.Code = s.Code);
    DECLARE @Inserted INT = @@ROWCOUNT;
    COMMIT;

    EXEC sys.sp_set_session_context @key = N'TenantId', @value = NULL;
    SELECT @Total AS FormRecords, @Inserted AS Inserted, @Skipped AS SkippedInvalidOrDuplicate,
           @Total - @Skipped - @Inserted AS AlreadyPresent;
END;
GO
