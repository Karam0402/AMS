/* One record of a form. No row when it does not exist or was deleted. */
CREATE OR ALTER PROCEDURE Data.usp_FormRecord_Get
    @FormCode       NVARCHAR(30),
    @RecordId       UNIQUEIDENTIFIER,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT r.PublicId AS Id, r.RecordNo, f.Code AS FormCode, r.FormVersionNo, r.DataJson,
           r.CreatedAt, r.CreatedBy, cu.DisplayName AS CreatedByName,
           r.ModifiedAt, r.ModifiedBy, mu.DisplayName AS ModifiedByName, r.RowVer
    FROM Data.FormRecord AS r
    JOIN Configuration.Form AS f ON f.FormId = r.FormId
    LEFT JOIN Security.UserAccount AS cu ON cu.UserId = r.CreatedBy
    LEFT JOIN Security.UserAccount AS mu ON mu.UserId = r.ModifiedBy
    WHERE r.TenantId = @TenantId AND f.Code = @FormCode AND r.PublicId = @RecordId AND r.IsDeleted = 0;
END;
GO
