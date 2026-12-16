# Phase 3: Core platform (steps 1 and 2)

Phase 3 makes the platform ready for real users: administrators create users and roles, people sign in under the password rules, and each organisation sets its own limits. Step 1 delivers the API and database. Step 2 (tenants and organisation masters), step 3 (logging and audit) and step 4 (admin screens) follow, each after approval.

## Decisions (approved)

| # | Decision |
| --- | --- |
| 1 | Password reset: an administrator sets a temporary password, valid 72 hours; the user must change it at next sign-in. |
| 2 | A SYSTEM tenant with a platform-operator role and a Tenants screen (step 2). |
| 3 | Organisation, department and location masters use the Core tables, as trees (step 2). |
| 4 | The imported locations are copied into `Core.Location` after approval, then the Location form is retired (step 2). |
| 5 | Retention: API and database logs 90 days, security events 1 year, business audit 7 years. |
| 6 | Build order: API first, then screens; each step runs on the PC for approval before GitHub. |

## What step 1 includes

| Area | Delivered |
| --- | --- |
| Users | List with filters (search, role, status active/inactive/locked, department), details, create with a temporary password and roles, edit details, deactivate (ends the user's sessions at once), unlock, reset password, see and end sessions. Edits carry a row version, so a stale edit returns 409 `USER_CHANGED`. |
| Guards (in the stored procedures) | Nobody changes their own roles (`OWN_ROLES`) or deactivates or resets their own account (`OWN_ACCOUNT`). Someone who is not an administrator can neither give the Administrator role nor any role holding a permission they lack (`ROLE_ESCALATION`). The organisation always keeps one active administrator (`LAST_ADMINISTRATOR`). |
| Roles | List with user and permission counts, details with permissions and users, create or edit (replaces the permission list), delete. The Administrator role always holds everything and cannot be edited (`ADMIN_ROLE_LOCKED`). System roles cannot be deleted (`SYSTEM_ROLE`); a role still held by users cannot be deleted (`ROLE_IN_USE`). A new built-in **Viewer** role holds every Platform permission ending in `.Read` or `.View`. |
| Permission catalogue | `GET /platform/permissions` lists what can be granted in your organisation. `System.*` permissions show only in the SYSTEM tenant; `Form.*` and `Dyn.*` permissions show only for your own forms and endpoints. |
| Password rules | At least 10 characters (an organisation can require more, up to 128), three of four kinds (lower, upper, digit, symbol), must not contain the user name, must not be a common password (7,688 common passwords from SecLists, MIT licence, including common words with digits or symbols added), and must not repeat the current or last 5 passwords (organisation can raise to 24). Every broken rule is returned at once as `WEAK_PASSWORD` with a plain message. |
| Temporary passwords | After an administrator creates a user or resets a password, sign-in returns `mustChangePassword: true` and the access token carries the `pwdchg` claim. Until the password is changed every endpoint except `/me`, `/me/password` and sign-in/refresh/sign-out answers 403 `PASSWORD_CHANGE_REQUIRED`. A temporary password older than 72 hours is refused at sign-in with `TEMP_PASSWORD_EXPIRED`, but only after the password itself is correct, so the message tells a guesser nothing. |
| Changing a password | `POST /me/password` checks the current password, the rules and the history, ends the user's other sessions and keeps the current one. A refresh then gives a token without the change-password flag. |
| Sessions | Each sign-in is one session (refresh-token family); access tokens carry its id in the `sid` claim. Users see where they are signed in (IP address, browser, start and last use) and can end any session; administrators with `Platform.Sessions.Manage` can do the same for others. |
| Organisation settings | Time zone, date format, currency, password length and history, failed attempts before lockout (3 to 5) and lockout minutes (15 to 1440), and log retention. Limits can be raised above the product minimums, never lowered. Sign-in uses the organisation's lockout rule. |
| Security events | New events: `TempPasswordExpired`, `PasswordChanged`, `PasswordChangeFailed`, `PasswordReset`, `AccountUnlocked`, `AccountDeactivated`, `RolesChanged`, `RoleSaved`, `RoleDeleted`, `SessionRevoked`. User, role and settings changes are also written to the business audit log with old and new values. |
| Permissions take effect at once | Role, user and deactivation changes clear the cached permissions of the organisation on this server. A deactivated or locked user holds no permissions from the next request. A role change does not end sessions; the new permissions apply from the next request. |
| Database | Migration 0009 (user columns, `Security.PasswordHistory`, `Core.TenantSetting` with checks, new permissions, Viewer role per tenant); 19 new stored procedures and 7 changed; both new tables under Row-Level Security |
| Tests | 104 unit, 9 architecture and 50 integration tests in total |

### New permissions

| Code | Meaning |
| --- | --- |
| `Platform.Sessions.Manage` | See and end other users' sessions |
| `Platform.Organization.Read` | View organisations, departments and locations (used in step 2) |
| `Platform.Organization.Manage` | Create and edit organisations, departments and locations (step 2) |
| `System.Tenants.Manage` | Create and manage tenants; SYSTEM tenant only (step 2) |

The organisation settings use the existing `Platform.Tenant.Manage` permission (the design note called it `Platform.Settings.Manage`; reusing the existing code avoids two permissions for the same thing).

## API endpoints

| Method | Route | Permission |
| --- | --- | --- |
| GET | `/api/v1/me` | signed in (allowed during a required password change) |
| POST | `/api/v1/me/password` | signed in (allowed during a required password change) |
| GET | `/api/v1/me/sessions` | signed in |
| DELETE | `/api/v1/me/sessions/{sessionId}` | signed in |
| GET | `/api/v1/platform/users?search=&role=&status=&department=&page=&pageSize=` | `Platform.Users.Read` |
| GET | `/api/v1/platform/users/{id}` | `Platform.Users.Read` |
| POST | `/api/v1/platform/users` | `Platform.Users.Manage` |
| PUT | `/api/v1/platform/users/{id}` | `Platform.Users.Manage` |
| PUT | `/api/v1/platform/users/{id}/roles` | `Platform.Users.Manage` |
| POST | `/api/v1/platform/users/{id}/reset-password` | `Platform.Users.Manage` |
| POST | `/api/v1/platform/users/{id}/unlock` | `Platform.Users.Manage` |
| GET | `/api/v1/platform/users/{id}/sessions` | `Platform.Sessions.Manage` |
| DELETE | `/api/v1/platform/users/{id}/sessions[?sessionId=]` | `Platform.Sessions.Manage` |
| GET | `/api/v1/platform/roles` | `Platform.Roles.Read` |
| GET | `/api/v1/platform/roles/{code}` | `Platform.Roles.Read` |
| PUT | `/api/v1/platform/roles/{code}` | `Platform.Roles.Manage` |
| DELETE | `/api/v1/platform/roles/{code}[?rowVersion=]` | `Platform.Roles.Manage` |
| GET | `/api/v1/platform/permissions` | `Platform.Roles.Read` |
| GET, PUT | `/api/v1/platform/settings` | `Platform.Tenant.Manage` |

### Error codes added

| HTTP | Codes |
| --- | --- |
| 400 | `WEAK_PASSWORD`, `WRONG_PASSWORD`, `PASSWORD_REUSED`, `INVALID_ROLES`, `UNKNOWN_ROLE`, `UNKNOWN_DEPARTMENT`, `UNKNOWN_LOCATION`, `INVALID_PERMISSIONS`, `UNKNOWN_PERMISSION`, `INVALID_SETTING`, `INVALID_STATUS`, `INVALID_ROLE_CODE`, `INVALID_ROW_VERSION` |
| 401 | `TEMP_PASSWORD_EXPIRED` |
| 403 | `PASSWORD_CHANGE_REQUIRED`, `OWN_ROLES`, `OWN_ACCOUNT`, `ROLE_ESCALATION`, `ADMIN_ROLE_LOCKED` |
| 404 | `USER_NOT_FOUND`, `ROLE_NOT_FOUND`, `SESSION_NOT_FOUND` |
| 409 | `USER_NAME_TAKEN`, `USER_CHANGED`, `ROLE_CHANGED`, `SETTINGS_CHANGED`, `LAST_ADMINISTRATOR`, `SYSTEM_ROLE`, `ROLE_IN_USE` |

## Notes for existing installations

- Run the migrator. Migration 0009 adds a settings row and a Viewer role to every existing organisation. Existing users keep their passwords and are not asked to change them.
- The user list no longer returns the internal numeric `userId`; use `publicId`.
- Web app: the sign-in response has a new `user.mustChangePassword` field. The change-password screen comes with the admin screens in step 4; until then, users created through the API change their password with `POST /api/v1/me/password`.

## Step 2: tenants and organisation masters

| Area | Delivered |
| --- | --- |
| Organisations | Flat list (company, branch or legal entity) with department and location counts. Create, update and deactivate; an organisation used by active departments or locations cannot be deactivated (`ORGANIZATION_IN_USE`). |
| Departments and locations | Trees of at most 10 levels. Locations have a type (Country, State, District, SubDistrict, City, Town, Village, Site, Building, Floor, Room, Area) and an address. The tree loads one level at a time, paged up to 500 rows, with a has-children flag. Search finds codes or names starting with the text and returns the path from the top. Save creates, edits or moves (new parent); the procedures refuse cycles (`TREE_CYCLE`), more than 10 levels including everything below a moved node (`TREE_TOO_DEEP`), deactivating a node with active children (`HAS_ACTIVE_CHILDREN`) and an active node under an inactive parent (`PARENT_INACTIVE`). Depth is kept for the node and everything below it. Deactivate instead of delete. |
| Import | Up to 5,000 rows per call as JSON (the Excel file is read in the browser in step 4). Preview by default (`validateOnly=true`) returns every problem with its row number; saving is all or nothing. Parents can be existing nodes or other rows in the file, in any order. Existing codes get their name (and type and address) updated; moves are done one at a time on the edit screen. One audit row per import. |
| Extra fields | Each master stores customer-defined extra fields as a JSON object (up to 64 KB), and `PUT /platform/master-forms/{master}` links a published Form Builder form to Organization, Department or Location. In this step the API checks that the extra fields are a JSON object; checking them against the linked form's rules comes with the edit screens in step 4. |
| Platform operator | The SYSTEM organisation (create it with the migrator: `--seed-tenant --Seed:TenantCode SYSTEM --Seed:TenantName "AMS Platform" --Seed:AdminUserName operator`) gets a Platform operator role. Operators list tenants with counts (active users, departments, locations, form records, last sign-in), create a tenant with its first administrator (temporary password, change within 72 hours), and suspend or reactivate a tenant. Counts are read on a connection bound to each tenant, so Row-Level Security stays in force and operators never see customer records. |
| Suspension | A suspended tenant cannot sign in, its sessions stop refreshing, and its users hold no permissions from the next request. SYSTEM cannot be suspended. |
| Security fix | Administrators of customer tenants no longer receive `System.*` permissions (the Administrator role holds every permission except `System.*` outside SYSTEM). |
| Your imported locations | `Admin.usp_Location_CopyFromForm` (owner login only) copies the Location form records into `Core.Location` as top-level locations, skipping codes that already exist; safe to run again. |
| Database | Migration 0010 (extra-field and depth columns, tree and search indexes, `Core.MasterForm` under Row-Level Security, operator role); 21 new procedures, 3 changed |
| Speed | With 649,633 locations at one level (SQL Server in Docker, 4 cores): first page 44 ms, page 3,000 74 ms, search by name 15 ms, search by code 14 ms, get 0–45 ms, save 42 ms |
| Tests | 104 unit, 9 architecture and 56 integration tests in total |

### Step 2 endpoints

| Method | Route | Permission |
| --- | --- | --- |
| GET | `/api/v1/platform/organizations[?includeInactive=]` | `Platform.Organization.Read` |
| PUT | `/api/v1/platform/organizations/{code}` | `Platform.Organization.Manage` |
| GET | `/api/v1/platform/{departments\|locations}?parent=&includeInactive=&page=&pageSize=` | `Platform.Organization.Read` |
| GET | `/api/v1/platform/{departments\|locations}/search?q=&top=` | `Platform.Organization.Read` |
| GET | `/api/v1/platform/{departments\|locations}/{code}` | `Platform.Organization.Read` |
| PUT | `/api/v1/platform/{departments\|locations}/{code}` | `Platform.Organization.Manage` |
| POST | `/api/v1/platform/{departments\|locations}/import?validateOnly=` | `Platform.Organization.Manage` |
| GET | `/api/v1/platform/master-forms` | `Platform.Organization.Read` |
| PUT | `/api/v1/platform/master-forms/{Organization\|Department\|Location}` | `Platform.Organization.Manage` |
| GET, POST | `/api/v1/system/tenants` | `System.Tenants.Manage` (SYSTEM only) |
| POST | `/api/v1/system/tenants/{code}/suspend` and `/reactivate` | `System.Tenants.Manage` (SYSTEM only) |

## Step 3: logs, audit and retention

Migration `0011_Log_Retention` adds time-range indexes on client logs, business audit and security events, the
`Logging.RetentionRun` table (one row per tenant per night) and the `Platform.Logs.Export` permission. The audit and
security immutability triggers now allow one kind of delete only: the retention procedure sets a flag on its own
connection, and the trigger still refuses any row younger than the tenant's retention period (error 53902/53903).
Updates are always refused.

New procedures (11): `Logging.usp_ApiLog_List`, `usp_DbLog_List`, `usp_SecurityEvent_List`, `usp_BusinessAudit_List`,
`usp_BusinessAudit_EntityHistory`, `usp_Retention_Tenants`, `usp_Retention_Status`, `usp_Retention_Purge`,
`usp_Retention_PurgeUnassigned`, `usp_Retention_Finish`.

### Step 3 endpoints

| Method and path | Permission | What it does |
| --- | --- | --- |
| GET /platform/logs/api | Platform.Logs.Read | API calls. Filters: from, to, user, endpoint (prefix), minStatus, maxStatus, minDurationMs, failedOnly |
| GET /platform/logs/database | Platform.Logs.Read | Stored procedure calls. Filters: procedure (prefix), minDurationMs, failedOnly |
| GET /platform/logs/security | Platform.Logs.Read | Security events. Filters: user, eventType, failedOnly |
| GET /platform/logs/retention | Platform.Logs.Read | Retention periods in force and the last 14 clean-ups |
| GET /platform/audit | Platform.Audit.Read | Business audit. Filters: user, module, entityType, entityId, action |
| GET /platform/audit/history | Platform.Audit.Read | History of one record (module, entityType, entityId) |
| GET /platform/logs/{api,database,security}/export, /platform/audit/export | the read permission + Platform.Logs.Export | CSV, at most 100,000 rows; the export is recorded as a `LogsExported` security event |

Lists are newest first, 100 rows a page (at most 500). Missing dates mean the last 24 hours; a range can be at most
366 days. Paging is by cursor: each page returns `nextCursor`, passed back as `before`. There is no total count,
because counting millions of log rows on every page would be slow.

### Nightly clean-up

A background service checks every 15 minutes. A tenant is cleaned once a day, starting between 02:00 and 06:00 in
its own time zone (from Application setting), or at the next check if it missed a whole day. It deletes in batches of
5,000 rows, at most 400 batches per log kind per night, so a large backlog is spread over several nights.
Periods come from the tenant settings: API, database and client logs use `ApiLogRetentionDays` (default 90),
security events `SecurityLogRetentionDays` (365), business audit `AuditRetentionDays` (2,555, about 7 years).
Logs recorded before sign-in (no tenant) use 90 and 365 days. Settings: `Retention:Enabled`, `StartHour`,
`WindowHours`, `BatchSize`, `MaxBatchesPerKind`, `CheckIntervalMinutes`.

## Step 4: administration screens

New screens in the web app, each shown only to users with the permission it needs:

- **Users** (`/admin/users`): search, status and role filters; new user with temporary password; edit drawer with
  Details, Roles, Sessions and History tabs; reset password, unlock, sign out of all devices.
- **Roles** (`/admin/roles`): permissions grouped by module, members, history. The administrator role is read-only.
- **Organisation** (`/admin/organisation`): Locations and Departments trees that load one level at a time (100 nodes
  per "Show more"), prefix search with the full path, edit drawer with History, "Add below", CSV import with a
  check step before saving; Companies; Extra fields (link a published form to a master). When a form is linked,
  its fields appear on the edit drawer and required fields are checked before saving.
- **Organisation settings** (`/admin/settings`), **Logs and audit** (`/admin/logs`: who changed what, API,
  database and security logs, retention runs, CSV download, trace by reference) and, for the platform operator,
  **Organisations** (`/system/tenants`).
- User menu: change password and "Where I'm signed in". After signing in with a temporary password the user sees
  only the change-password page until they choose their own.
