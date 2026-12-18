/*
  The organisation's statuses with their type and the categories they are limited to (empty: all categories).
  An organisation that has none yet (a new tenant) first gets the standard set, whose codes match the asset lifecycle.
*/
CREATE OR ALTER PROCEDURE Core.usp_Status_List
    @IncludeInactive BIT = 0,
    @TenantId        INT,
    @UserId          BIGINT,
    @CorrelationId   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;

    EXEC Core.usp_Status_EnsureDefaults @TenantId = @TenantId, @UserId = @UserId;

    SELECT s.Code, s.Name, p.Code AS ParentCode, p.Name AS ParentName, t.Code AS StatusTypeCode, t.Name AS StatusTypeName, s.Description, s.SortOrder, s.IsActive,
           (SELECT STRING_AGG(c.Code, N',') WITHIN GROUP (ORDER BY c.Code)
            FROM Core.StatusCategory AS sc JOIN Core.Category AS c ON c.CategoryId = sc.CategoryId
            WHERE sc.StatusId = s.StatusId) AS CategoryCodes,
           COALESCE(mu.DisplayName, cu.DisplayName) AS ChangedBy, COALESCE(s.ModifiedAt, s.CreatedAt) AS ChangedAt,
           s.RowVer
    FROM Core.Status AS s
    JOIN Core.StatusType AS t ON t.StatusTypeId = s.StatusTypeId
    LEFT JOIN Core.Status AS p ON p.StatusId = s.ParentStatusId
    LEFT JOIN Security.UserAccount AS mu ON mu.UserId = s.ModifiedBy
    LEFT JOIN Security.UserAccount AS cu ON cu.UserId = s.CreatedBy
    WHERE s.TenantId = @TenantId AND (@IncludeInactive = 1 OR s.IsActive = 1)
    ORDER BY t.SortOrder, s.SortOrder, s.Name;  -- the screen nests children under their parent
END;
GO
