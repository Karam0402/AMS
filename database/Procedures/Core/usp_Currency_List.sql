/* The currencies master (Core.Currency). Shared by every organisation, so it takes no tenant. */
CREATE OR ALTER PROCEDURE Core.usp_Currency_List
    @IncludeInactive BIT = 0
AS
BEGIN
    SET NOCOUNT ON;
    SELECT c.CurrencyCode AS Code, c.Name, c.Symbol, c.DecimalPlaces, c.SortOrder, c.IsActive, c.RowVer
    FROM Core.Currency c
    WHERE c.IsActive = 1 OR @IncludeInactive = 1
    ORDER BY c.SortOrder, c.CurrencyCode;
END;
GO
