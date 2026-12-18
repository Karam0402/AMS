/*
  Vendors become an organisation-level master like categories: Asset.Vendor moves to Core.Vendor (same rows, ids
  and keys). Vendors are flat (no parent/child). Adds the vendor form's fields: address parts, three government
  registration numbers (TaxNumber is registration no. 1), rating, customer and ticket flags, amount, location, notes.
*/
ALTER SECURITY POLICY Security.TenantIsolationPolicy
    DROP FILTER PREDICATE ON Asset.Vendor,
    DROP BLOCK PREDICATE ON Asset.Vendor;
GO
ALTER SCHEMA Core TRANSFER Asset.Vendor;
GO
ALTER SECURITY POLICY Security.TenantIsolationPolicy
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.Vendor,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.Vendor;
GO
EXEC sp_rename N'Core.Vendor.Address', N'AddressLine1', N'COLUMN';
GO
ALTER TABLE Core.Vendor ALTER COLUMN AddressLine1 NVARCHAR(200) NULL;
GO
ALTER TABLE Core.Vendor ADD
    AddressLine2           NVARCHAR(200)  NULL,
    City                   NVARCHAR(100)  NULL,
    State                  NVARCHAR(100)  NULL,
    PostalCode             NVARCHAR(20)   NULL,
    Country                NVARCHAR(100)  NULL,
    RegistrationNo2        NVARCHAR(50)   NULL,
    RegistrationNo3        NVARCHAR(50)   NULL,
    Rating                 TINYINT        NULL CONSTRAINT CK_Vendor_Rating CHECK (Rating BETWEEN 1 AND 5),
    IsCustomer             BIT            NOT NULL CONSTRAINT DF_Vendor_IsCustomer DEFAULT 0,
    ShowInTicketReportedBy BIT            NOT NULL CONSTRAINT DF_Vendor_ShowInTicket DEFAULT 0,
    CreateUser             BIT            NOT NULL CONSTRAINT DF_Vendor_CreateUser DEFAULT 0,
    Amount                 DECIMAL(18, 2) NULL,
    LocationId             INT            NULL CONSTRAINT FK_Vendor_Location REFERENCES Core.Location (LocationId),
    Notes                  NVARCHAR(2000) NULL;
GO
CREATE INDEX IX_Vendor_Location ON Core.Vendor (LocationId) WHERE LocationId IS NOT NULL;
GO
