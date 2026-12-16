# Phase 6: Asset audit

Phase 6 adds physical verification: plan an audit campaign for a scope, assign auditors, scan assets on site from a phone, find what does not match, review and reconcile each discrepancy, and approve and close the campaign.

Karam asked for all remaining phases to be built in one go and reviewed at the end, so the choices below were made with the standard option and are listed for that review.

## Decisions to review

| # | Decision | Why |
| --- | --- | --- |
| 1 | Scope is one of: every asset, a location, a department or a category (each including everything below it), one employee's assets, or a list of tags. | Covers the scopes in the brief with one setting. |
| 2 | The list of expected assets is taken when counting starts, not when the campaign is planned. Disposed assets are left out. | The count then matches the register on the day it begins. |
| 3 | Workflow Planned → In progress → Verified (nothing wrong) or Discrepancy found → Under review → Approved → Closed. A reviewer can send it back for a recount (reason required); a planned or in-progress campaign can be cancelled (reason required). | Follows the brief; recount covers locked rooms and late finds. |
| 4 | Discrepancies: missing, unregistered, found where it was not expected (out of scope), wrong location, wrong owner, damaged (condition Poor or Damaged), and duplicate tag. | All the kinds named in the brief. |
| 5 | Scanning the same tag twice asks first; only a confirmed second scan counts as a duplicate tag. | Avoids false duplicates from accidental double scans. |
| 6 | Location and owner checks run only when the auditor records them. The scanner remembers "I am counting at" per campaign on the device. | One setting per room, instead of per scan. |
| 7 | Reconciliation options: accept, update the asset record (moves it to where and with whom it was found), send to repair, mark lost, or link an unregistered find to a newly registered asset. Changes to assets go through the asset module's own move procedure, so they appear in the asset's movements and audit trail. | Keeps the asset register the single source of truth. |
| 8 | Roles: Audit.Campaigns.Manage plans, starts, reviews and reconciles; Audit.Campaigns.Conduct scans in campaigns you are an auditor of (and sees only those); Audit.Campaigns.Approve approves and closes; Audit.Campaigns.Read views everything. | Separates counting from approval. |
| 9 | Phone scanning uses a handheld scanner or keyboard (types the code and Enter), or the camera where the browser can read barcodes (Chrome on Android). The label's QR code holds the asset page address; the scanner reads the tag from it. No offline mode yet. | No app install needed; offline counting can follow if sites have no signal. |
| 10 | Evidence photos are attached to the campaign (same file rules as Phase 4). | Simple first step; per-asset photos can follow. |

## What it includes

| Area | Delivered |
| --- | --- |
| Database (`0014_Asset_Audit.sql`) | `AssetAudit.Campaign`, `AssetAudit.CampaignAuditor`, `AssetAudit.AuditItem` under row-level security; permissions above. |
| Procedures | `usp_Campaign_List/Get/Save/Act`, `usp_Item_Scan/Set/Resolve/List`, `usp_Dashboard`, `usp_Asset_History`. Every change writes the business audit log. |
| API | `/audit/campaigns` (list, get, save, `/start`, `/submit`, `/review`, `/approve`, `/recount`, `/close`, `/cancel`, `/items`, `/scan`, `/items/{id}`, `/items/{id}/resolve`, `/documents`), `/audit/dashboard`, `/audit/assets/{tag}/history`. |
| Screens | Audit campaigns with dashboard (accuracy, discrepancies by kind, assets not verified in 12 months), planning drawer, campaign page with progress stepper, counts, asset list by result, set-result and reconcile drawer, phone scanner, and an "Audits" tab on each asset. |
| Tests | Integration: clean count to closed, discrepancies reconciled into the register, recount and out-of-scope, auditor limits. Unit: workflow steps by role. |
