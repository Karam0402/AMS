/*
  Turns the master codes of the asset form into ids, refusing unknown or inactive ones. Shared by usp_Asset_Register and
  usp_Asset_Update. @StatusCode NULL picks the standard status: Allocated when a user is given, otherwise In store.
  Status rules: an Allotted status needs "Transferred to"; an Unallotted one must not have it, nor a department.
*/
CREATE OR ALTER PROCEDURE Asset.usp_Asset_ResolveRefs
    @TenantId             INT,
    @UserId               BIGINT,
    @CategoryCode         NVARCHAR(50),
    @StatusCode           NVARCHAR(50),
    @LocationCode         NVARCHAR(50),
    @DepartmentCode       NVARCHAR(50),
    @AssignedUserName     NVARCHAR(100),
    @BrandCode            NVARCHAR(50),
    @ModelCode            NVARCHAR(50),
    @VendorCode           NVARCHAR(50),
    @WarrantyVendorCode   NVARCHAR(50),
    @AmcVendorCode        NVARCHAR(50),
    @CurrentStatusId      INT = NULL,
    @CurrentUserId        BIGINT = NULL,
    @CategoryId           INT OUTPUT,
    @StatusId             INT OUTPUT,
    @StatusTypeId         TINYINT OUTPUT,
    @LocationId           INT OUTPUT,
    @DepartmentId         INT OUTPUT,
    @AssignedUserId       BIGINT OUTPUT,
    @BrandId              INT OUTPUT,
    @BrandName            NVARCHAR(200) OUTPUT,
    @ModelId              INT OUTPUT,
    @ModelName            NVARCHAR(200) OUTPUT,
    @VendorId             INT OUTPUT,
    @WarrantyVendorId     INT OUTPUT,
    @AmcVendorId          INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT @CategoryId = NULL, @StatusId = NULL, @StatusTypeId = NULL, @LocationId = NULL, @DepartmentId = NULL, @AssignedUserId = NULL,
           @BrandId = NULL, @BrandName = NULL, @ModelId = NULL, @ModelName = NULL, @VendorId = NULL, @WarrantyVendorId = NULL, @AmcVendorId = NULL;

    SET @CategoryId = (SELECT CategoryId FROM Core.Category WHERE TenantId = @TenantId AND Code = @CategoryCode AND IsActive = 1);
    IF @CategoryId IS NULL THROW 50416, 'UNKNOWN_CATEGORY|The category does not exist or is inactive.', 1;

    IF @LocationCode IS NOT NULL
    BEGIN
        SET @LocationId = (SELECT LocationId FROM Core.Location WHERE TenantId = @TenantId AND Code = @LocationCode AND IsDeleted = 0 AND IsActive = 1);
        IF @LocationId IS NULL THROW 50413, 'UNKNOWN_LOCATION|The location does not exist or is inactive.', 1;
    END;
    IF @DepartmentCode IS NOT NULL
    BEGIN
        SET @DepartmentId = (SELECT DepartmentId FROM Core.Department WHERE TenantId = @TenantId AND Code = @DepartmentCode AND IsDeleted = 0 AND IsActive = 1);
        IF @DepartmentId IS NULL THROW 50414, 'UNKNOWN_DEPARTMENT|The department does not exist or is inactive.', 1;
    END;
    IF @AssignedUserName IS NOT NULL
    BEGIN
        SET @AssignedUserId = (SELECT UserId FROM Security.UserAccount WHERE TenantId = @TenantId AND NormalizedUserName = UPPER(@AssignedUserName) AND IsActive = 1);
        IF @AssignedUserId IS NULL THROW 50422, 'UNKNOWN_USER|The user does not exist or is inactive.', 1;
    END;
    IF @BrandCode IS NOT NULL
    BEGIN
        SELECT @BrandId = BrandId, @BrandName = Name FROM Core.Brand WHERE TenantId = @TenantId AND Code = @BrandCode AND IsActive = 1;
        IF @BrandId IS NULL THROW 50417, 'UNKNOWN_BRAND|The brand does not exist or is inactive.', 1;
    END;
    IF @ModelCode IS NOT NULL
    BEGIN
        SELECT @ModelId = ModelId, @ModelName = Name FROM Core.Model WHERE TenantId = @TenantId AND Code = @ModelCode AND IsActive = 1;
        IF @ModelId IS NULL THROW 50418, 'UNKNOWN_MODEL|The model does not exist or is inactive.', 1;
    END;
    IF @VendorCode IS NOT NULL
    BEGIN
        SET @VendorId = (SELECT VendorId FROM Core.Vendor WHERE TenantId = @TenantId AND Code = @VendorCode);
        IF @VendorId IS NULL THROW 50415, 'UNKNOWN_VENDOR|The vendor does not exist.', 1;
    END;
    IF @WarrantyVendorCode IS NOT NULL
    BEGIN
        SET @WarrantyVendorId = (SELECT VendorId FROM Core.Vendor WHERE TenantId = @TenantId AND Code = @WarrantyVendorCode);
        IF @WarrantyVendorId IS NULL THROW 50415, 'UNKNOWN_VENDOR|The warranty vendor does not exist.', 1;
    END;
    IF @AmcVendorCode IS NOT NULL
    BEGIN
        SET @AmcVendorId = (SELECT VendorId FROM Core.Vendor WHERE TenantId = @TenantId AND Code = @AmcVendorCode);
        IF @AmcVendorId IS NULL THROW 50415, 'UNKNOWN_VENDOR|The AMC vendor does not exist.', 1;
    END;

    EXEC Core.usp_Status_EnsureDefaults @TenantId = @TenantId, @UserId = @UserId;
    IF @StatusCode IS NULL
        SET @StatusId = ISNULL(@CurrentStatusId, Asset.fn_StatusOfLifecycle(@TenantId, CASE WHEN @AssignedUserId IS NULL THEN 'InStore' ELSE 'Allocated' END));
    ELSE
    BEGIN
        SET @StatusId = (SELECT StatusId FROM Core.Status WHERE TenantId = @TenantId AND Code = @StatusCode AND (IsActive = 1 OR StatusId = @CurrentStatusId));
        IF @StatusId IS NULL THROW 50419, 'UNKNOWN_STATUS|The status does not exist or is inactive.', 1;
    END;
    SET @StatusTypeId = (SELECT StatusTypeId FROM Core.Status WHERE StatusId = @StatusId);

    -- A discarded status is reached through the status change and dispose steps, which keep the history right.
    IF @StatusTypeId = 3 AND ISNULL(@CurrentStatusId, -1) <> @StatusId
        THROW 50430, 'STATUS_NOT_ALLOWED|Discarded statuses are set from the asset page (Change status or Dispose).', 1;
    -- Checked when the status or the user changes, so an asset already in a state the old steps allowed (in repair while
    -- still assigned, lost while assigned) can still be edited.
    IF ISNULL(@CurrentStatusId, -1) <> @StatusId OR ISNULL(@CurrentUserId, -1) <> ISNULL(@AssignedUserId, -1)
    BEGIN
        IF @StatusTypeId = 1 AND @AssignedUserId IS NULL
            THROW 50431, 'USER_REQUIRED|An allotted status needs a user in Transferred to.', 1;
        IF @StatusTypeId = 2 AND @AssignedUserId IS NOT NULL
            THROW 50432, 'USER_NOT_ALLOWED|Only an allotted status can have a user in Transferred to. Choose an allotted status or clear the user.', 1;
        IF @StatusTypeId = 2 AND @DepartmentId IS NOT NULL
            THROW 50433, 'DEPARTMENT_NOT_ALLOWED|Only an allotted status can have a department. Choose an allotted status or clear the department.', 1;
    END;
END;
GO
