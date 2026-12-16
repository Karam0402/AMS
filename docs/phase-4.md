# Phase 4: Asset module

Phase 4 adds the asset register: masters (categories, types, vendors), registration with generated tags and custom fields, the lifecycle (allocate, transfer, return, repair, lost, retire, dispose), movement history, attachments, labels with QR codes and barcodes, and the screens for all of it.

Karam asked for all remaining phases to be built in one go and reviewed at the end, so the choices below were made with the standard option and are listed for that review.

## Decisions to review

| # | Decision | Why |
| --- | --- | --- |
| 1 | Asset tags come from the tenant's `ASSET` number sequence, seeded at provisioning as `AST-{YYYY}-{N}` (for example `AST-2026-00001`). A tag can also be typed in at registration. | Uses the number sequence built in Phase 1, so an organisation can change the pattern without code. |
| 2 | Codes and tags allow letters, digits and `. _ -`, no slash. | They appear in URLs such as `/asset/assets/{tag}`. |
| 3 | Serial numbers are unique within an organisation (`DUPLICATE_SERIAL`). Empty serials are allowed. | Duplicate serials are the most common data-entry error. |
| 4 | Categories form a tree up to 5 levels. Each type belongs to one category and can link a published form for its custom fields (stored as JSON on the asset). | Same metadata approach as the organisation masters. |
| 5 | Custom fields are checked in the browser against the type's form; server validation against the form is a follow-up. | Keeps registration fast; the same follow-up exists for organisation masters. |
| 6 | Lifecycle: In store → Allocated → (Return) In store. In store or Allocated → In repair or Lost. In store → Retired. In repair, Retired, Lost → In store. Dispose only from In store, In repair, Retired or Lost, and it is final. | Matches common ITAM practice; the database enforces the same rules as the API. |
| 7 | New assets always start In store; allocation is a separate step that records who, where and when. | Every allocation then has its own movement row and audit entry. |
| 8 | Attachments are stored on disk under `App_Data/documents` (configurable `Documents:RootPath`), up to 20 MB, with an allow-list of types (PDF, images, Office, text, CSV) and a check that the file's first bytes match its extension. No virus scanning yet. | Simple to run on one server; storage is behind `IDocumentStore`, so Azure Blob or S3 can replace it later. |
| 9 | Labels are 70 × 40 mm with a QR code holding the asset page address and a Code 128 barcode holding the tag. | Phones open the asset from the QR code; handheld scanners in audits read the barcode. |
| 10 | Other modules read assets only through the view `Asset.vw_AssetRef`. | Keeps Maintenance, Tickets and Audit from depending on the Asset tables directly. |

## What it includes

| Area | Delivered |
| --- | --- |
| Database (`0012_Asset.sql`) | `Asset.Category`, `Asset.AssetType`, `Asset.Vendor`, `Asset.Asset`, `Asset.AssetMovement`, `Core.Document`, all under row-level security; filtered unique indexes for tag and serial; `Asset.vw_AssetRef`; permissions `Asset.Assets.Read`, `Asset.Assets.Manage`, `Asset.Assets.Move`, `Asset.Assets.Dispose`, `Asset.Masters.Manage`. |
| Procedures | `Asset.usp_Category_List/Save`, `usp_AssetType_List/Save`, `usp_Vendor_List/Save`, `usp_Asset_Register`, `usp_Asset_Update` (records only the fields that changed), `usp_Asset_Move`, `usp_Asset_Get`, `usp_Asset_Search` (category, location and department filters include everything below), `usp_Asset_History`; `Core.usp_Document_Create/List/Get/Delete`. Every change writes the business audit log. |
| API | `GET/PUT /asset/categories`, `/asset/types`, `/asset/vendors`; `GET/POST /asset/assets`, `GET/PUT /asset/assets/{tag}`; `POST /asset/assets/{tag}/allocate`, `/transfer`, `/return`, `/status`, `/dispose`; `GET /asset/assets/{tag}/history`; `GET/POST/DELETE /asset/assets/{tag}/documents`. Edits and moves carry a row version, so a stale change returns 409. |
| Shared attachments | `IDocumentStore` and `MapDocumentEndpoints` are in the building blocks, so tickets, work orders and audits reuse them in later phases. Downloads are sent with `nosniff` and a sandbox CSP. |
| Screens | Asset register (search, status, sort, more filters kept in the URL), Register/Edit dialog with the type's custom fields, asset page (overview, movements timeline, files, change history), lifecycle dialogs, printable label, Asset setup (categories tree, types with form link, vendors). |
| Tests | 6 integration tests (masters and row versions, registration and search, the full lifecycle, updates, attachments and tenant isolation, permissions) and unit tests for the lifecycle rules. |
