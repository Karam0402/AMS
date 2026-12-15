# Phase 3: Core platform (step 1: users, roles and sign-in)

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
