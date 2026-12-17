/* Statuses can sit under a parent status of the same status type (at most 3 levels), like categories. */
ALTER TABLE Core.Status ADD ParentStatusId INT NULL
    CONSTRAINT FK_Status_Parent FOREIGN KEY REFERENCES Core.Status (StatusId);
GO
ALTER TABLE Core.Status ADD CONSTRAINT CK_Status_NotOwnParent CHECK (ParentStatusId IS NULL OR ParentStatusId <> StatusId);
GO
CREATE INDEX IX_Status_Parent ON Core.Status (TenantId, ParentStatusId);
GO
