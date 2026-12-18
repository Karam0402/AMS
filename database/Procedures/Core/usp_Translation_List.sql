/*
  The Translation Manager's rows for one language, English beside it.
  @Scope 'global': the global text (Core.Translation). @Scope 'tenant': also the organisation's own wording
  (Core.TenantTranslation) and the text the organisation's users see.
  For 'tenant' the organisation's master data (data.<LIST>.<CODE>, Core.fn_TranslationMasterData) is listed too,
  its English being the item's name.
  @MissingOnly: keys with no text in the language yet (for 'tenant', neither global nor the organisation's).
  @Search matches the key or any of the texts. TotalCount is the number of rows before paging.
*/
CREATE OR ALTER PROCEDURE Core.usp_Translation_List
    @LanguageCode   VARCHAR(10),
    @Scope          VARCHAR(10) = 'global',
    @Search         NVARCHAR(200) = NULL,
    @KeyPrefix      VARCHAR(100) = NULL,
    @MissingOnly    BIT = 0,
    @Offset         INT = 0,
    @Limit          INT = 100,
    @TenantId       INT,
    @UserId         BIGINT,
    @CorrelationId  VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF NOT EXISTS (SELECT 1 FROM Core.Language WHERE LanguageCode = @LanguageCode)
        THROW 51950, 'UNKNOWN_LANGUAGE|The language does not exist.', 1;
    IF @Scope NOT IN ('global', 'tenant')
        THROW 50952, 'INVALID_SCOPE|Choose global or tenant.', 1;

    DECLARE @Tenant BIT = CASE WHEN @Scope = 'tenant' THEN 1 ELSE 0 END;
    DECLARE @Like NVARCHAR(210) = CASE WHEN NULLIF(LTRIM(RTRIM(@Search)), N'') IS NULL THEN NULL
                                       ELSE N'%' + REPLACE(REPLACE(REPLACE(LTRIM(RTRIM(@Search)), N'[', N'[[]'), N'%', N'[%]'), N'_', N'[_]') + N'%' END;
    SET @Limit = CASE WHEN @Limit IS NULL OR @Limit < 1 THEN 100 WHEN @Limit > 50000 THEN 50000 ELSE @Limit END;
    SET @Offset = CASE WHEN @Offset IS NULL OR @Offset < 0 THEN 0 ELSE @Offset END;

    WITH English AS (
        SELECT TextKey, Text FROM Core.fn_TranslationEnglish()
        UNION ALL
        SELECT m.TextKey, m.Text FROM Core.fn_TranslationMasterData(@TenantId) m
        WHERE @Tenant = 1 AND NOT EXISTS (SELECT 1 FROM Core.Translation t WHERE t.LanguageCode = 'en' AND t.TextKey = m.TextKey)
    ), Keys AS (
        SELECT TextKey FROM English
        UNION
        SELECT TextKey FROM Core.Translation WHERE LanguageCode = @LanguageCode
        UNION
        SELECT TextKey FROM Core.TenantTranslation WHERE @Tenant = 1 AND TenantId = @TenantId AND LanguageCode IN (@LanguageCode, 'en')
    ), Rows AS (
        SELECT k.TextKey,
               e.Text AS EnglishText,
               CASE WHEN @LanguageCode = 'en' THEN e.Text ELSE g.Text END AS GlobalText,
               CASE WHEN @Tenant = 1 THEN o.Text END AS OrganisationText,
               COALESCE(CASE WHEN @Tenant = 1 THEN o.Text END, CASE WHEN @LanguageCode = 'en' THEN e.Text ELSE g.Text END) AS LanguageText,
               CASE WHEN @Tenant = 1 AND o.TextKey IS NOT NULL THEN o.ModifiedAt ELSE g.ModifiedAt END AS ModifiedAt
        FROM Keys k
        LEFT JOIN English e ON e.TextKey = k.TextKey
        LEFT JOIN Core.Translation g ON g.LanguageCode = @LanguageCode AND g.TextKey = k.TextKey
        LEFT JOIN Core.TenantTranslation o ON @Tenant = 1 AND o.TenantId = @TenantId AND o.LanguageCode = @LanguageCode AND o.TextKey = k.TextKey
    )
    SELECT r.TextKey, r.EnglishText, r.GlobalText, r.OrganisationText, r.ModifiedAt, COUNT(*) OVER () AS TotalCount
    FROM Rows r
    WHERE (@KeyPrefix IS NULL OR r.TextKey LIKE @KeyPrefix + '%')
      AND (@MissingOnly = 0 OR r.LanguageText IS NULL)
      AND (@Like IS NULL OR r.TextKey LIKE @Like OR r.EnglishText LIKE @Like OR r.GlobalText LIKE @Like OR r.OrganisationText LIKE @Like)
    ORDER BY r.TextKey
    OFFSET @Offset ROWS FETCH NEXT @Limit ROWS ONLY;
END;
GO
