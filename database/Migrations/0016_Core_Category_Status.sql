/*
  Organisation-level masters shared by every module (assets, tickets, maintenance, audit).
  - Asset.Category moves to Core.Category (same rows, ids and keys; only the schema changes).
  - Core.StatusType: fixed business types that asset operations depend on. Not addable or editable.
  - Core.Status: each organisation's statuses, each of one status type, optionally limited to some categories.
*/

-- 1. Core.Category: move the table with its data. Row-level security is re-attached around the move.
ALTER SECURITY POLICY Security.TenantIsolationPolicy
    DROP FILTER PREDICATE ON Asset.Category,
    DROP BLOCK PREDICATE ON Asset.Category;
GO
DROP VIEW Asset.vw_AssetRef;
GO
ALTER SCHEMA Core TRANSFER Asset.Category;
GO
ALTER SECURITY POLICY Security.TenantIsolationPolicy
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.Category,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.Category;
GO
/* The read-only shape of an asset that other modules may use. Columns here are a contract: add, never remove. */
CREATE VIEW Asset.vw_AssetRef
AS
SELECT a.TenantId, a.AssetId, a.AssetTag, a.Name, a.Status, a.Condition, a.SerialNumber, a.CategoryId, c.Code AS CategoryCode,
       c.Name AS CategoryName, a.LocationId, a.DepartmentId, a.AssignedUserId, a.PurchaseCost, a.WarrantyExpiry
FROM Asset.Asset a
INNER JOIN Core.Category c ON c.CategoryId = a.CategoryId
WHERE a.IsDeleted = 0;
GO
CREATE OR ALTER FUNCTION Reporting.fn_CategoryTree (@TenantId INT, @Code NVARCHAR(50))
RETURNS TABLE
AS
RETURN
    WITH t AS (SELECT CategoryId FROM Core.Category WHERE TenantId = @TenantId AND Code = @Code
               UNION ALL SELECT c.CategoryId FROM Core.Category c INNER JOIN t ON c.ParentCategoryId = t.CategoryId WHERE c.TenantId = @TenantId)
    SELECT CategoryId FROM t;
GO

-- 2. Core.StatusType: fixed data, the same for every organisation.
CREATE TABLE Core.StatusType
(
    StatusTypeId  TINYINT        NOT NULL,
    Code          VARCHAR(20)    NOT NULL,
    Name          NVARCHAR(100)  NOT NULL,
    Description   NVARCHAR(500)  NOT NULL,
    SortOrder     TINYINT        NOT NULL,
    CONSTRAINT PK_StatusType PRIMARY KEY CLUSTERED (StatusTypeId),
    CONSTRAINT UQ_StatusType_Code UNIQUE (Code)
);
GO
INSERT INTO Core.StatusType (StatusTypeId, Code, Name, Description, SortOrder) VALUES
    (1, 'Allotted',   N'Allotted assets',   N'The asset is with a person: "Transferred to" (assigned user) is required.', 1),
    (2, 'Unallotted', N'Unallotted assets', N'The asset is not with anyone, for example in store or in repair. No user is assigned.', 2),
    (3, 'Discarded',  N'Discarded assets',  N'The asset has left service. These statuses are offered as the reason when discarding an asset.', 3);
GO
CREATE TRIGGER Core.trg_StatusType_ReadOnly ON Core.StatusType
INSTEAD OF INSERT, UPDATE, DELETE
AS
BEGIN
    THROW 53310, 'STATUS_TYPE_FIXED|Status types are fixed business data and cannot be added, changed or removed.', 1;
END;
GO

-- 3. Core.Status: each organisation's statuses.
CREATE TABLE Core.Status
(
    StatusId      INT IDENTITY(1,1) NOT NULL,
    TenantId      INT            NOT NULL,
    Code          NVARCHAR(50)   NOT NULL,
    Name          NVARCHAR(100)  NOT NULL,
    StatusTypeId  TINYINT        NOT NULL,
    Description   NVARCHAR(500)  NULL,
    SortOrder     INT            NOT NULL CONSTRAINT DF_Status_SortOrder DEFAULT 0,
    IsActive      BIT            NOT NULL CONSTRAINT DF_Status_IsActive DEFAULT 1,
    CreatedBy     BIGINT         NULL,
    CreatedAt     DATETIME2(3)   NOT NULL CONSTRAINT DF_Status_CreatedAt DEFAULT SYSUTCDATETIME(),
    ModifiedBy    BIGINT         NULL,
    ModifiedAt    DATETIME2(3)   NULL,
    RowVer        ROWVERSION     NOT NULL,
    CONSTRAINT PK_Status PRIMARY KEY CLUSTERED (StatusId),
    CONSTRAINT UQ_Status_Tenant_Code UNIQUE (TenantId, Code),
    CONSTRAINT FK_Status_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_Status_Type FOREIGN KEY (StatusTypeId) REFERENCES Core.StatusType (StatusTypeId)
);
GO
CREATE INDEX IX_Status_Tenant_Type ON Core.Status (TenantId, StatusTypeId, SortOrder) INCLUDE (Code, Name, IsActive);
GO

/* Categories a status is limited to. No rows: the status applies to every category. */
CREATE TABLE Core.StatusCategory
(
    TenantId    INT NOT NULL,
    StatusId    INT NOT NULL,
    CategoryId  INT NOT NULL,
    CONSTRAINT PK_StatusCategory PRIMARY KEY CLUSTERED (StatusId, CategoryId),
    CONSTRAINT FK_StatusCategory_Tenant FOREIGN KEY (TenantId) REFERENCES Core.Tenant (TenantId),
    CONSTRAINT FK_StatusCategory_Status FOREIGN KEY (StatusId) REFERENCES Core.Status (StatusId),
    CONSTRAINT FK_StatusCategory_Category FOREIGN KEY (CategoryId) REFERENCES Core.Category (CategoryId)
);
GO

-- Standard statuses for every existing organisation (codes match the asset lifecycle values).
INSERT INTO Core.Status (TenantId, Code, Name, StatusTypeId, SortOrder)
SELECT t.TenantId, d.Code, d.Name, d.StatusTypeId, d.SortOrder
FROM Core.Tenant AS t
CROSS JOIN (VALUES
    (N'INSTORE',   N'In store',  2, 10),
    (N'ALLOCATED', N'Allocated', 1, 20),
    (N'INREPAIR',  N'In repair', 2, 30),
    (N'RETIRED',   N'Retired',   3, 40),
    (N'LOST',      N'Lost',      3, 50),
    (N'DISPOSED',  N'Disposed',  3, 60)
) AS d (Code, Name, StatusTypeId, SortOrder);
GO

ALTER SECURITY POLICY Security.TenantIsolationPolicy
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.Status,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.Status,
    ADD FILTER PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.StatusCategory,
    ADD BLOCK PREDICATE Security.fn_TenantAccessPredicate(TenantId) ON Core.StatusCategory;
GO
