/*
  System scope (no tenant): the registry of procedures dynamic endpoints may call, with their parameters.
  IsAvailable is checked live against the procedure's real signature: a procedure that is missing, inactive, lacks the
  injected @TenantId/@UserId/@CorrelationId, or whose parameters differ from the registry cannot be used.
  Result 1: procedures. Result 2: parameters.
*/
CREATE OR ALTER PROCEDURE Configuration.usp_ApprovedProcedure_List
AS
BEGIN
    SET NOCOUNT ON;

    SELECT p.ApprovedProcedureId,
           p.SchemaName + N'.' + p.ProcedureName AS Name,
           p.Description, p.Kind, p.ResultShape,
           CAST(CASE WHEN p.IsActive = 1
                      AND o.ObjectId IS NOT NULL
                      AND (SELECT COUNT(*) FROM sys.parameters AS sp
                           WHERE sp.object_id = o.ObjectId AND sp.name IN (N'@TenantId', N'@UserId', N'@CorrelationId')) = 3
                      AND NOT EXISTS (
                          SELECT 1 FROM Configuration.ApprovedProcedureParam AS rp
                          WHERE rp.ApprovedProcedureId = p.ApprovedProcedureId
                            AND NOT EXISTS (
                                SELECT 1 FROM sys.parameters AS sp
                                WHERE sp.object_id = o.ObjectId
                                  AND sp.name = N'@' + rp.ParamName
                                  AND sp.is_output = 0
                                  AND TYPE_NAME(sp.user_type_id) = rp.SqlType
                                  AND (rp.SqlType <> 'nvarchar' OR sp.max_length = ISNULL(rp.MaxLength * 2, -1))
                                  AND (rp.SqlType <> 'decimal' OR (sp.precision = rp.NumericPrecision AND sp.scale = rp.NumericScale))))
                      AND NOT EXISTS (
                          SELECT 1 FROM sys.parameters AS sp
                          WHERE sp.object_id = o.ObjectId
                            AND sp.name NOT IN (N'@TenantId', N'@UserId', N'@CorrelationId')
                            AND NOT EXISTS (SELECT 1 FROM Configuration.ApprovedProcedureParam AS rp
                                            WHERE rp.ApprovedProcedureId = p.ApprovedProcedureId AND N'@' + rp.ParamName = sp.name))
                     THEN 1 ELSE 0 END AS BIT) AS IsAvailable
    FROM Configuration.ApprovedProcedure AS p
    OUTER APPLY (SELECT pr.object_id AS ObjectId
                 FROM sys.procedures AS pr
                 WHERE pr.object_id = OBJECT_ID(QUOTENAME(p.SchemaName) + N'.' + QUOTENAME(p.ProcedureName))) AS o
    ORDER BY p.SchemaName, p.ProcedureName;

    SELECT rp.ApprovedProcedureId, rp.ParamName AS Name, rp.SqlType, rp.MaxLength, rp.NumericPrecision AS [Precision], rp.NumericScale AS Scale, rp.IsRequired
    FROM Configuration.ApprovedProcedureParam AS rp
    ORDER BY rp.ApprovedProcedureId, rp.SortOrder, rp.ParamName;
END;
GO
