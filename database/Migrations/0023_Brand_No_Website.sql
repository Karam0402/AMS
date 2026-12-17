/* The brand master keeps brand fields only: code, name, description, active. Website is removed. */
IF COL_LENGTH(N'Core.Brand', N'Website') IS NOT NULL
    ALTER TABLE Core.Brand DROP COLUMN Website;
GO
