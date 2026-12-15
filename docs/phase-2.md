# Phase 2: Form Builder and dynamic API (steps 1 and 2)

Phase 2 lets an administrator design data forms and expose API endpoints without writing code or deploying. Steps 1 and 2 deliver the database, the API and the dynamic API engine. Step 3 (the React Form Builder UI) follows once the UI design is approved.

## What is included

| Area | Delivered |
| --- | --- |
| Forms | Forms with sections and 11 field types (text, long text, whole number, decimal, date, date and time, yes/no, dropdown, multi-select, email, phone). Each form is a JSON draft that is checked and frozen on publish; sections and fields are copied to relational tables. One draft and one published version per form; older versions are kept as Retired. |
| Field rules | Required, required-when and visible-when conditions, length, minimum and maximum, earliest and latest date, allowed values, regular-expression patterns (run on the linear-time engine, so a bad pattern can't hang the server), unique, searchable, default values, hidden (retired) fields |
| Publishing safety | Every problem is returned at once. A published field can be hidden but never removed or retyped, so old records always render. A draft changed by someone else is never published unchecked (row version). |
| Dropdown lists | Tenant-managed lists; items left out of a save are deactivated, never deleted |
| Records | Create, read, update, soft delete and history for any published form. Data is checked and normalised against the published version. Unique and searchable fields are indexed in `Data.FormRecordIndex`. Record numbers come from a per-form number sequence (`LAPTOP-00001`). Row-version concurrency returns 409 `RECORD_CHANGED`. Every change is written to record history and the immutable business audit log. |
| Per-form permissions | Publishing a form creates `Form.{CODE}.View`, `Create`, `Edit` and `Delete`, so access can be granted form by form |
| Dynamic API | Approved procedure registry (`Configuration.ApprovedProcedure`), checked live against each procedure's real signature. Tenant-designed endpoints at `/api/v1/dyn/{code}` and `/api/v1/dyn/{code}/{id}`, versioned and published like forms, each with its own permission `Dyn.{code}.Execute` and optional rate limit. Parameters come from the route, query string, body, whole body or a fixed value, and are converted to the declared SQL type. POST and PUT endpoints can check the body against a published form first. |
| Database | Migrations 0007 (forms, lookups, records, history) and 0008 (dynamic API); 23 new stored procedures; all new tenant tables under the Row-Level Security policy; new `Data` schema with EXECUTE for the app role |
| Tests | 82 unit, 9 architecture and 35 integration tests in total (Phase 1 included) |

## API endpoints

| Method | Route | Permission |
| --- | --- | --- |
| GET | `/api/v1/configuration/field-types` | `Configuration.Forms.View` |
| GET, POST | `/api/v1/configuration/forms` | View / `Configuration.Forms.Design` |
| GET | `/api/v1/configuration/forms/{code}` | `Configuration.Forms.View` |
| GET, PUT | `/api/v1/configuration/forms/{code}/draft` | `Configuration.Forms.Design` |
| POST | `/api/v1/configuration/forms/{code}/publish` | `Configuration.Forms.Publish` |
| GET | `/api/v1/configuration/forms/{code}/versions/{no}` | `Configuration.Forms.View` |
| GET | `/api/v1/configuration/lookups` | `Configuration.Forms.View` |
| GET, PUT | `/api/v1/configuration/lookups/{code}` | signed in / `Configuration.Lookups.Manage` |
| GET | `/api/v1/forms/{code}/definition` | `Form.{CODE}.View` or `Configuration.Forms.View` |
| GET, POST | `/api/v1/forms/{code}/records` | `Form.{CODE}.View` / `Create` |
| GET, PUT, DELETE | `/api/v1/forms/{code}/records/{id}` | `Form.{CODE}.View` / `Edit` / `Delete` |
| GET | `/api/v1/forms/{code}/records/{id}/history` | `Form.{CODE}.View` |
| GET | `/api/v1/configuration/procedures` | `Configuration.Api.Manage` |
| GET, POST | `/api/v1/configuration/endpoints` | `Configuration.Api.Manage` |
| GET | `/api/v1/configuration/endpoints/{code}` | `Configuration.Api.Manage` |
| GET, PUT | `/api/v1/configuration/endpoints/{code}/draft` | `Configuration.Api.Manage` |
| POST | `/api/v1/configuration/endpoints/{code}/publish` | `Configuration.Api.Manage` |
| GET, POST, PUT, DELETE | `/api/v1/dyn/{code}[/{id}]` | `Dyn.{code}.Execute` |

## Approving a stored procedure for dynamic endpoints

Approval is a DBA decision made in a reviewed migration script, never through the API. Add a migration that inserts the procedure and its parameters:

```sql
INSERT INTO Configuration.ApprovedProcedure (SchemaName, ProcedureName, Description, Kind, ResultShape, ApprovedBy)
VALUES (N'Asset', N'usp_Asset_Search', N'Search assets by tag', 'Read', 'Paged', N'DBA name');

INSERT INTO Configuration.ApprovedProcedureParam (ApprovedProcedureId, ParamName, SqlType, MaxLength, IsRequired, SortOrder)
VALUES (SCOPE_IDENTITY(), N'Tag', 'nvarchar', 50, 1, 1);
```

The procedure must take `@TenantId`, `@UserId` and `@CorrelationId` (injected by AMS) and check `@TenantId` against `SESSION_CONTEXT`. Every other parameter must be listed with its exact type. Procedures in the `Admin`, `Security`, `Logging` and `dbo` schemas can't be approved. If the procedure's signature later stops matching its approval, its endpoints stop working until it is reviewed again.

## Changes from the design note

- **Schemas.** Form metadata uses the existing `Configuration` schema (the note said `Config`). Records use a new `Data` schema, as planned.
- **Search and uniqueness.** Instead of computed columns per field, the procedures maintain `Data.FormRecordIndex` (one row per searchable or unique value). This works for every tenant's own fields without schema changes.
- **Routes.** Builder routes sit under `/api/v1/configuration/...`; record routes under `/api/v1/forms/{code}/...`.
- **No file field yet.** File upload needs storage and virus scanning, so it moves to the asset phase.
- **Registry check.** Approved procedures are checked against their real signatures whenever the registry loads (at first use, then every 5 minutes, and always before a publish), rather than only at startup.
- **Permission cache.** Publishing clears cached permissions on the server that handled it, so the new `Form.*` and `Dyn.*` permissions work at once there; other servers pick them up within 60 seconds.

## Step 3: React Form Builder UI

The web app in `web/` (React 19, TypeScript, Vite, TanStack Query, React Router) follows the approved mock-up: graphite top bar, white side navigation, teal accent, Inter text and Space Grotesk headings.

Screens:

- **Sign in.** Organisation code, user name and password. The session survives a page reload through the refresh cookie and renews itself a minute before the access token expires.
- **Forms.** Search, paging, and a New form dialog that suggests the code from the name.
- **Form Builder.** Field palette (drag onto the form or click to add after the selected field), sections with 1 to 4 columns, drag to reorder or move between sections, up and down buttons for keyboard users, and a settings panel for label, code, section, required, unique, searchable, dropdown list, rules, default, help text and conditions. Published fields can only be hidden. Save draft, Preview (live conditions) and Publish. Server validation errors are shown on the field they belong to.
- **Records.** Pick a published form, then search, page, create, edit and delete records in a side panel built from the form definition, with required-when and shown-when conditions, and a History tab that lists each change.
- **Dropdown lists.** Create lists, add, reorder, rename or retire items.

API addition: `POST /api/v1/auth/web/login`, `/refresh` and `/logout`. They work like `/auth/*` but keep the refresh token in a Secure, HttpOnly, SameSite=Strict cookie scoped to `/api/v1/auth/web`. Refresh and logout also need the header `X-AMS-Client: web`, which a cross-site form cannot send.

Checks: 16 web unit tests (layout editing, conditions, payload shaping, token refresh), 3 new API integration tests for the cookie flow, and an end-to-end browser run that signs in, creates a list and a form, publishes it, enters records, hits the unique and required-when rules, edits a record, reads its history, reloads and signs out.
