/*
  Allocate / Transfer dialog fields, kept on the movement they belong to:
  - StatusId:  the organisation's status the asset moves to ("Transfer status", Core.Status).
  - VendorId:  the vendor involved in the move (Core.Vendor), for example a courier or a repair shop.
  - CcUsers:   the people copied on the move ("Person CC"), a JSON array of user names. Each gets an email,
               queued in Core.OutboxMessage (EventType Asset.MovementCc.Email) in the same transaction.
*/
ALTER TABLE Asset.AssetMovement ADD
    StatusId  INT            NULL,
    VendorId  INT            NULL,
    CcUsers   NVARCHAR(MAX)  NULL;
GO
ALTER TABLE Asset.AssetMovement ADD
    CONSTRAINT FK_AssetMovement_Status FOREIGN KEY (StatusId) REFERENCES Core.Status (StatusId),
    CONSTRAINT FK_AssetMovement_Vendor FOREIGN KEY (VendorId) REFERENCES Core.Vendor (VendorId),
    CONSTRAINT CK_AssetMovement_CcUsers CHECK (CcUsers IS NULL OR ISJSON(CcUsers) = 1);
GO
