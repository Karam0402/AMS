/*
  Platform › Currencies: the currencies master (Core.Currency), kept by the SYSTEM organisation like Core.Language.
  Every Currency dropdown reads it (lookup list SYS_CURRENCIES), and amounts are shown with the symbol kept here
  (₹ for INR), so the symbol can be changed without a release. Each user can pick their own display currency from
  the profile menu (Security.UserAccount.CurrencyCode, already there; NULL = the organisation's).
  No row-level security: it is a platform catalogue shared by every organisation.
*/
CREATE TABLE Core.Currency
(
    CurrencyCode   CHAR(3)        NOT NULL,
    Name           NVARCHAR(100)  NOT NULL,
    Symbol         NVARCHAR(10)   NOT NULL,
    DecimalPlaces  TINYINT        NOT NULL CONSTRAINT DF_Currency_DecimalPlaces DEFAULT 2,
    SortOrder      INT            NOT NULL CONSTRAINT DF_Currency_SortOrder DEFAULT 1000,
    IsActive       BIT            NOT NULL CONSTRAINT DF_Currency_IsActive DEFAULT 1,
    CreatedBy      BIGINT         NULL,
    CreatedAt      DATETIME2(3)   NOT NULL CONSTRAINT DF_Currency_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy     BIGINT         NULL,
    ModifiedAt     DATETIME2(3)   NULL,
    RowVer         ROWVERSION     NOT NULL,
    CONSTRAINT PK_Currency PRIMARY KEY CLUSTERED (CurrencyCode),
    CONSTRAINT CK_Currency_Code CHECK (CurrencyCode LIKE '[A-Z][A-Z][A-Z]'),
    CONSTRAINT CK_Currency_Decimals CHECK (DecimalPlaces <= 4)
);
GO

/* The ISO 4217 currencies, with English names, symbols and decimals. The five most used here come first. */
INSERT INTO Core.Currency (CurrencyCode, Name, Symbol, DecimalPlaces, SortOrder)
VALUES
    ('AED', N'United Arab Emirates Dirham', N'د.إ', 2, 50),
    ('AFN', N'Afghan Afghani', N'؋', 0, 1000),
    ('ALL', N'Albanian Lek', N'ALL', 0, 1000),
    ('AMD', N'Armenian Dram', N'֏', 2, 1000),
    ('ANG', N'Netherlands Antillean Guilder', N'ANG', 2, 1000),
    ('AOA', N'Angolan Kwanza', N'Kz', 2, 1000),
    ('ARS', N'Argentine Peso', N'$', 2, 1000),
    ('AUD', N'Australian Dollar', N'A$', 2, 1000),
    ('AWG', N'Aruban Florin', N'AWG', 2, 1000),
    ('AZN', N'Azerbaijani Manat', N'₼', 2, 1000),
    ('BAM', N'Bosnia-Herzegovina Convertible Mark', N'KM', 2, 1000),
    ('BBD', N'Barbadian Dollar', N'$', 2, 1000),
    ('BDT', N'Bangladeshi Taka', N'৳', 2, 1000),
    ('BGN', N'Bulgarian Lev', N'BGN', 2, 1000),
    ('BHD', N'Bahraini Dinar', N'BD', 3, 1000),
    ('BIF', N'Burundian Franc', N'BIF', 0, 1000),
    ('BMD', N'Bermudan Dollar', N'$', 2, 1000),
    ('BND', N'Brunei Dollar', N'$', 2, 1000),
    ('BOB', N'Bolivian Boliviano', N'Bs', 2, 1000),
    ('BRL', N'Brazilian Real', N'R$', 2, 1000),
    ('BSD', N'Bahamian Dollar', N'$', 2, 1000),
    ('BTN', N'Bhutanese Ngultrum', N'BTN', 2, 1000),
    ('BWP', N'Botswanan Pula', N'P', 2, 1000),
    ('BYN', N'Belarusian Ruble', N'BYN', 2, 1000),
    ('BZD', N'Belize Dollar', N'$', 2, 1000),
    ('CAD', N'Canadian Dollar', N'C$', 2, 1000),
    ('CDF', N'Congolese Franc', N'CDF', 2, 1000),
    ('CHF', N'Swiss Franc', N'CHF', 2, 1000),
    ('CLP', N'Chilean Peso', N'$', 0, 1000),
    ('CNY', N'Chinese Yuan', N'¥', 2, 1000),
    ('COP', N'Colombian Peso', N'$', 0, 1000),
    ('CRC', N'Costa Rican Colón', N'₡', 2, 1000),
    ('CUC', N'Cuban Convertible Peso', N'$', 2, 1000),
    ('CUP', N'Cuban Peso', N'$', 2, 1000),
    ('CVE', N'Cape Verdean Escudo', N'CVE', 2, 1000),
    ('CZK', N'Czech Koruna', N'Kč', 2, 1000),
    ('DJF', N'Djiboutian Franc', N'DJF', 0, 1000),
    ('DKK', N'Danish Krone', N'kr', 2, 1000),
    ('DOP', N'Dominican Peso', N'$', 2, 1000),
    ('DZD', N'Algerian Dinar', N'DZD', 2, 1000),
    ('EGP', N'Egyptian Pound', N'E£', 2, 1000),
    ('ERN', N'Eritrean Nakfa', N'ERN', 2, 1000),
    ('ETB', N'Ethiopian Birr', N'ETB', 2, 1000),
    ('EUR', N'Euro', N'€', 2, 30),
    ('FJD', N'Fijian Dollar', N'$', 2, 1000),
    ('FKP', N'Falkland Islands Pound', N'£', 2, 1000),
    ('GBP', N'British Pound', N'£', 2, 40),
    ('GEL', N'Georgian Lari', N'₾', 2, 1000),
    ('GHS', N'Ghanaian Cedi', N'GH₵', 2, 1000),
    ('GIP', N'Gibraltar Pound', N'£', 2, 1000),
    ('GMD', N'Gambian Dalasi', N'GMD', 2, 1000),
    ('GNF', N'Guinean Franc', N'FG', 0, 1000),
    ('GTQ', N'Guatemalan Quetzal', N'Q', 2, 1000),
    ('GYD', N'Guyanaese Dollar', N'$', 2, 1000),
    ('HKD', N'Hong Kong Dollar', N'HK$', 2, 1000),
    ('HNL', N'Honduran Lempira', N'L', 2, 1000),
    ('HRK', N'Croatian Kuna', N'kn', 2, 1000),
    ('HTG', N'Haitian Gourde', N'HTG', 2, 1000),
    ('HUF', N'Hungarian Forint', N'Ft', 0, 1000),
    ('IDR', N'Indonesian Rupiah', N'Rp', 0, 1000),
    ('ILS', N'Israeli New Shekel', N'₪', 2, 1000),
    ('INR', N'Indian Rupee', N'₹', 2, 10),
    ('IQD', N'Iraqi Dinar', N'IQD', 0, 1000),
    ('IRR', N'Iranian Rial', N'IRR', 0, 1000),
    ('ISK', N'Icelandic Króna', N'kr', 0, 1000),
    ('JMD', N'Jamaican Dollar', N'$', 2, 1000),
    ('JOD', N'Jordanian Dinar', N'JOD', 3, 1000),
    ('JPY', N'Japanese Yen', N'¥', 0, 1000),
    ('KES', N'Kenyan Shilling', N'KES', 2, 1000),
    ('KGS', N'Kyrgyz Som', N'⃀', 2, 1000),
    ('KHR', N'Cambodian Riel', N'៛', 2, 1000),
    ('KMF', N'Comorian Franc', N'CF', 0, 1000),
    ('KPW', N'North Korean Won', N'₩', 0, 1000),
    ('KRW', N'South Korean Won', N'₩', 0, 1000),
    ('KWD', N'Kuwaiti Dinar', N'د.ك', 3, 1000),
    ('KYD', N'Cayman Islands Dollar', N'$', 2, 1000),
    ('KZT', N'Kazakhstani Tenge', N'₸', 2, 1000),
    ('LAK', N'Laotian Kip', N'₭', 0, 1000),
    ('LBP', N'Lebanese Pound', N'L£', 0, 1000),
    ('LKR', N'Sri Lankan Rupee', N'Rs', 2, 1000),
    ('LRD', N'Liberian Dollar', N'$', 2, 1000),
    ('LSL', N'Lesotho Loti', N'LSL', 2, 1000),
    ('LYD', N'Libyan Dinar', N'LYD', 3, 1000),
    ('MAD', N'Moroccan Dirham', N'MAD', 2, 1000),
    ('MDL', N'Moldovan Leu', N'MDL', 2, 1000),
    ('MGA', N'Malagasy Ariary', N'Ar', 0, 1000),
    ('MKD', N'Macedonian Denar', N'MKD', 2, 1000),
    ('MMK', N'Myanmar Kyat', N'K', 0, 1000),
    ('MNT', N'Mongolian Tugrik', N'₮', 2, 1000),
    ('MOP', N'Macanese Pataca', N'MOP', 2, 1000),
    ('MRU', N'Mauritanian Ouguiya', N'MRU', 2, 1000),
    ('MUR', N'Mauritian Rupee', N'Rs', 2, 1000),
    ('MVR', N'Maldivian Rufiyaa', N'MVR', 2, 1000),
    ('MWK', N'Malawian Kwacha', N'MWK', 2, 1000),
    ('MXN', N'Mexican Peso', N'Mex$', 2, 1000),
    ('MYR', N'Malaysian Ringgit', N'RM', 2, 1000),
    ('MZN', N'Mozambican Metical', N'MZN', 2, 1000),
    ('NAD', N'Namibian Dollar', N'$', 2, 1000),
    ('NGN', N'Nigerian Naira', N'₦', 2, 1000),
    ('NIO', N'Nicaraguan Córdoba', N'C$', 2, 1000),
    ('NOK', N'Norwegian Krone', N'kr', 2, 1000),
    ('NPR', N'Nepalese Rupee', N'रु', 2, 1000),
    ('NZD', N'New Zealand Dollar', N'NZ$', 2, 1000),
    ('OMR', N'Omani Rial', N'ر.ع.', 3, 1000),
    ('PAB', N'Panamanian Balboa', N'PAB', 2, 1000),
    ('PEN', N'Peruvian Sol', N'PEN', 2, 1000),
    ('PGK', N'Papua New Guinean Kina', N'PGK', 2, 1000),
    ('PHP', N'Philippine Peso', N'₱', 2, 1000),
    ('PKR', N'Pakistani Rupee', N'₨', 0, 1000),
    ('PLN', N'Polish Zloty', N'zł', 2, 1000),
    ('PYG', N'Paraguayan Guarani', N'₲', 0, 1000),
    ('QAR', N'Qatari Riyal', N'ر.ق', 2, 1000),
    ('RON', N'Romanian Leu', N'lei', 2, 1000),
    ('RSD', N'Serbian Dinar', N'RSD', 2, 1000),
    ('RUB', N'Russian Ruble', N'₽', 2, 1000),
    ('RWF', N'Rwandan Franc', N'RF', 0, 1000),
    ('SAR', N'Saudi Riyal', N'﷼', 2, 1000),
    ('SBD', N'Solomon Islands Dollar', N'$', 2, 1000),
    ('SCR', N'Seychellois Rupee', N'SCR', 2, 1000),
    ('SDG', N'Sudanese Pound', N'SDG', 2, 1000),
    ('SEK', N'Swedish Krona', N'kr', 2, 1000),
    ('SGD', N'Singapore Dollar', N'S$', 2, 1000),
    ('SHP', N'St. Helena Pound', N'£', 2, 1000),
    ('SLE', N'Sierra Leonean Leone', N'SLE', 2, 1000),
    ('SLL', N'Sierra Leonean Leone (1964—2022)', N'SLL', 0, 1000),
    ('SOS', N'Somali Shilling', N'SOS', 0, 1000),
    ('SRD', N'Surinamese Dollar', N'$', 2, 1000),
    ('SSP', N'South Sudanese Pound', N'£', 2, 1000),
    ('STN', N'São Tomé & Príncipe Dobra', N'Db', 2, 1000),
    ('SVC', N'Salvadoran Colón', N'SVC', 2, 1000),
    ('SYP', N'Syrian Pound', N'£', 0, 1000),
    ('SZL', N'Swazi Lilangeni', N'SZL', 2, 1000),
    ('THB', N'Thai Baht', N'฿', 2, 1000),
    ('TJS', N'Tajikistani Somoni', N'TJS', 2, 1000),
    ('TMT', N'Turkmenistani Manat', N'TMT', 2, 1000),
    ('TND', N'Tunisian Dinar', N'TND', 3, 1000),
    ('TOP', N'Tongan Paʻanga', N'T$', 2, 1000),
    ('TRY', N'Turkish Lira', N'₺', 2, 1000),
    ('TTD', N'Trinidad & Tobago Dollar', N'$', 2, 1000),
    ('TWD', N'New Taiwan Dollar', N'NT$', 2, 1000),
    ('TZS', N'Tanzanian Shilling', N'TZS', 2, 1000),
    ('UAH', N'Ukrainian Hryvnia', N'₴', 2, 1000),
    ('UGX', N'Ugandan Shilling', N'UGX', 0, 1000),
    ('USD', N'US Dollar', N'$', 2, 20),
    ('UYU', N'Uruguayan Peso', N'$', 2, 1000),
    ('UZS', N'Uzbekistani Som', N'UZS', 2, 1000),
    ('VES', N'Venezuelan Bolívar', N'VES', 2, 1000),
    ('VND', N'Vietnamese Dong', N'₫', 0, 1000),
    ('VUV', N'Vanuatu Vatu', N'VUV', 0, 1000),
    ('WST', N'Samoan Tala', N'WST', 2, 1000),
    ('XAF', N'Central African CFA Franc', N'FCFA', 0, 1000),
    ('XCD', N'East Caribbean Dollar', N'EC$', 2, 1000),
    ('XCG', N'Caribbean guilder', N'Cg.', 2, 1000),
    ('XDR', N'Special Drawing Rights', N'XDR', 2, 1000),
    ('XOF', N'West African CFA Franc', N'F CFA', 0, 1000),
    ('XPF', N'CFP Franc', N'CFPF', 0, 1000),
    ('XSU', N'Sucre', N'XSU', 2, 1000),
    ('YER', N'Yemeni Rial', N'YER', 0, 1000),
    ('ZAR', N'South African Rand', N'R', 2, 1000),
    ('ZMW', N'Zambian Kwacha', N'ZK', 2, 1000),
    ('ZWG', N'Zimbabwean Gold', N'ZWG', 2, 1000),
    ('ZWL', N'Zimbabwean Dollar (2009–2024)', N'ZWL', 2, 1000)
;
GO

/* Currencies already in use by an organisation, user or asset but missing from the list above stay valid. */
INSERT INTO Core.Currency (CurrencyCode, Name, Symbol)
SELECT DISTINCT c.Code, c.Code, c.Code
FROM (SELECT RTRIM(CurrencyCode) AS Code FROM Core.TenantSetting
      UNION SELECT RTRIM(DefaultCurrency) FROM Core.Tenant
      UNION SELECT RTRIM(CurrencyCode) FROM Security.UserAccount WHERE CurrencyCode IS NOT NULL
      UNION SELECT RTRIM(CurrencyCode) FROM Asset.Asset WHERE CurrencyCode IS NOT NULL) AS c
WHERE c.Code LIKE '[A-Z][A-Z][A-Z]' AND NOT EXISTS (SELECT 1 FROM Core.Currency x WHERE x.CurrencyCode = c.Code);
GO

IF NOT EXISTS (SELECT 1 FROM Security.Permission WHERE Code = N'System.Currencies.Manage')
    INSERT INTO Security.Permission (Code, Module, Description)
    VALUES (N'System.Currencies.Manage', N'System', N'Maintain the currencies master: names, symbols, decimals and which are offered (SYSTEM tenant only)');
GO

DECLARE @Platform INT = (SELECT MenuId FROM Core.Menu WHERE Code = 'PLATFORM');
IF @Platform IS NOT NULL AND NOT EXISTS (SELECT 1 FROM Core.Menu WHERE Code = 'PLT_CURRENCIES')
BEGIN
    INSERT INTO Core.Menu (Code, Label, ParentMenuId, Route, Icon, SortOrder)
    VALUES ('PLT_CURRENCIES', N'Currencies', @Platform, N'/system/currencies', 'currency', 36);
    INSERT INTO Core.MenuPermission (MenuId, PermissionCode) VALUES (SCOPE_IDENTITY(), N'System.Currencies.Manage');
END;

INSERT INTO Core.ProductMenu (ProductId, MenuId)
SELECT p.ProductId, m.MenuId
FROM Core.Product p
JOIN Core.Menu m ON m.Code = 'PLT_CURRENCIES'
WHERE p.Code = 'CORE'
  AND NOT EXISTS (SELECT 1 FROM Core.ProductMenu x WHERE x.ProductId = p.ProductId AND x.MenuId = m.MenuId);
GO
