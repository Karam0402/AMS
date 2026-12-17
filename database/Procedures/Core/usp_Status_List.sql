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

    IF NOT EXISTS (SELECT 1 FROM Core.Status WHERE TenantId = @TenantId)
        INSERT INTO Core.Status (TenantId, Code, Name, StatusTypeId, SortOrder, CreatedBy)
        SELECT @TenantId, d.Code, d.Name, d.StatusTypeId, d.SortOrder, @UserId
        FROM (VALUES
            (N'INSTORE',   N'In store',  2, 10),
            (N'ALLOCATED', N'Allocated', 1, 20),
            (N'INREPAIR',  N'In repair', 2, 30),
            (N'RETIRED',   N'Retired',   3, 40),
            (N'LOST',      N'Lost',      3, 50),
            (N'DISPOSED',  N'Disposed',  3, 60)
        ) AS d (Code, Name, StatusTypeId, SortOrder)
        WHERE NOT EXISTS (SELECT 1 FROM Core.Status WHERE TenantId = @TenantId);

    SELECT s.Code, s.Name, t.Code AS StatusTypeCode, t.Name AS StatusTypeName, s.Description, s.SortOrder, s.IsActive,
           (SELECT STRING_AGG(c.Code, N',') WITHIN GROUP (ORDER BY c.Code)
            FROM Core.StatusCategory AS sc JOIN Core.Category AS c ON c.CategoryId = sc.CategoryId
            WHERE sc.StatusId = s.StatusId) AS CategoryCodes,
           s.RowVer
    FROM Core.Status AS s
    JOIN Core.StatusType AS t ON t.StatusTypeId = s.StatusTypeId
    WHERE s.TenantId = @TenantId AND (@IncludeInactive = 1 OR s.IsActive = 1)
    ORDER BY t.SortOrder, s.SortOrder, s.Name;
END;
GO
