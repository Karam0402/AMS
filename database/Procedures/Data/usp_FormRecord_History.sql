/* Change history of one record, newest first. Includes deleted records so their trail stays visible. */
CREATE OR ALTER PROCEDURE Data.usp_FormRecord_History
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

    SELECT h.ChangeType, h.FormVersionNo, h.OldDataJson, h.NewDataJson, h.ChangedBy, u.DisplayName AS ChangedByName,
           h.ChangedAt, h.CorrelationId
    FROM Data.FormRecordHistory AS h
    JOIN Data.FormRecord AS r ON r.RecordId = h.RecordId
    JOIN Configuration.Form AS f ON f.FormId = r.FormId
    LEFT JOIN Security.UserAccount AS u ON u.UserId = h.ChangedBy
    WHERE r.TenantId = @TenantId AND f.Code = @FormCode AND r.PublicId = @RecordId
    ORDER BY h.FormRecordHistoryId DESC;
END;
GO
