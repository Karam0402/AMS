/* Label templates, optionally of one data source (and form). Includes the design so the list can show previews. */
CREATE OR ALTER PROCEDURE Core.usp_LabelTemplate_List
    @SourceType      VARCHAR(20) = NULL,
    @FormCode        NVARCHAR(30) = NULL,
    @IncludeInactive BIT = 0,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    SELECT t.Code, t.Name, t.SourceType, t.FormCode, t.Unit, t.Width, t.Height, t.LayoutJson, t.DesignJson, t.IsDefault, t.IsActive,
           COALESCE(mu.DisplayName, cu.DisplayName) AS ChangedBy, COALESCE(t.ModifiedAt, t.CreatedAt) AS ChangedAt, t.RowVer
    FROM Core.LabelTemplate t
    LEFT JOIN Security.UserAccount mu ON mu.UserId = t.ModifiedBy
    LEFT JOIN Security.UserAccount cu ON cu.UserId = t.CreatedBy
    WHERE t.TenantId = @TenantId
      AND (@IncludeInactive = 1 OR t.IsActive = 1)
      AND (@SourceType IS NULL OR t.SourceType = @SourceType)
      AND (@FormCode IS NULL OR t.FormCode = @FormCode)
    ORDER BY t.SourceType, t.IsDefault DESC, t.Name, t.Code;
END;
GO
