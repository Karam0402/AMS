# AMS: Enterprise Dynamic Asset Management System

AMS is a metadata-driven asset management platform built as a **modular monolith**: one ASP.NET Core API, isolated business modules, and one SQL Server database with a schema per module. All data access goes through stored procedures, and tenant isolation is enforced inside SQL Server with Row-Level Security.

| Phase | What it adds | Notes |
| --- | --- | --- |
| 1 | Foundation: tenants, users, roles, permissions, logging and audit | [docs/phase-1.md](docs/phase-1.md) |
| 2 | Form builder and dynamic API | [docs/phase-2.md](docs/phase-2.md) |
| 3 | Core platform: organisation, settings, master data | [docs/phase-3.md](docs/phase-3.md) |
| 4 | Assets: register, lifecycle, QR labels | [docs/phase-4.md](docs/phase-4.md) |
| 5 | Maintenance and service desk tickets | [docs/phase-5.md](docs/phase-5.md) |
| 6 | Asset audit campaigns and phone scanning | [docs/phase-6.md](docs/phase-6.md) |
| 7 | Dashboard, reports, Excel/PDF/CSV export | [docs/phase-7.md](docs/phase-7.md) |
| 8 | Release build, IIS install, backups, test pass | [docs/phase-8.md](docs/phase-8.md) |

**Installing on a server:** see [docs/phase-8.md](docs/phase-8.md#install-on-a-windows-server). The sections below are for development.

## Prerequisites (Windows)

| Tool | Version | Notes |
| --- | --- | --- |
| .NET SDK | 10.0 | `winget install Microsoft.DotNet.SDK.10` |
| SQL Server | 2022 (Developer or Express) | Enable **SQL Server and Windows Authentication mode** (the API signs in with a SQL login). Or use Docker, below. |
| IDE | Visual Studio 2022 17.14+ / Visual Studio 2026, or Rider | Open `AMS.slnx` |
| Docker Desktop | optional | Needed for integration tests and the Docker stack |

## Run locally against your SQL Server

All commands run from the repository root (for example `D:\Projects\AMS`) in PowerShell.

**1. Create the database, the API login and a demo tenant.** The migrator signs in with your Windows account by default (`Server=localhost;Integrated Security=true`). Choose your own passwords; the API password must not contain the login name.

```powershell
dotnet run --project src/Host/Ams.DbMigrator -- --ensure-database --create-app-login --seed-tenant `
  --AppLogin:Password "Choose_A_Strong_Api_Pwd1!" `
  --Seed:AdminPassword "Choose_Admin_Pwd1!"
```

For a named instance add `--ConnectionStrings:Owner "Server=localhost\SQLEXPRESS;Database=AMS;Integrated Security=true;TrustServerCertificate=true"`.

**2. Give the API its secrets** (stored outside the repository with .NET user secrets):

```powershell
cd src/Host/Ams.Api
dotnet user-secrets set "Database:ConnectionString" "Server=localhost;Database=AMS;User Id=ams_app;Password=Choose_A_Strong_Api_Pwd1!;TrustServerCertificate=true"
dotnet user-secrets set "Jwt:SigningKey" "replace-with-a-random-string-of-at-least-32-characters"
cd ../../..
```

**3. Start the API:**

```powershell
dotnet run --project src/Host/Ams.Api
```

Open https://localhost:7180/swagger. Call `POST /api/v1/auth/login` with:

```json
{ "tenantCode": "DEMO", "userName": "admin", "password": "Choose_Admin_Pwd1!" }
```

Click **Authorize**, paste the `accessToken`, and try `GET /api/v1/me`, `GET /api/v1/platform/users`, and `GET /api/v1/platform/logs/trace/{correlationId}` using the `X-Correlation-Id` returned by any earlier call.

## Run the web app

The React app lives in `web/`. It needs Node.js 22 or later and the API running on http://localhost:5180 (`dotnet run --project src/Host/Ams.Api`).

```powershell
cd web
npm install
npm run dev
```

Open http://localhost:5173 and sign in with the organisation code, user name and password. The dev server forwards `/api` to the API, so the browser sees one site. To use another API address, set `$env:AMS_API_URL` before `npm run dev`.

The access token stays in memory. The refresh token is a Secure, HttpOnly, SameSite=Strict cookie scoped to `/api/v1/auth/web`, so scripts on the page cannot read it.

## Run everything in Docker

```powershell
cd deploy
copy .env.example .env    # then edit the passwords
docker compose up --build
```

AMS (app and API) is at http://localhost:8080 and SQL Server at `localhost,14333`. Sign in to organisation DEMO as admin with `AMS_ADMIN_PASSWORD`.

## Tests

```powershell
dotnet test tests/Ams.UnitTests
dotnet test tests/Ams.ArchitectureTests
dotnet test tests/Ams.IntegrationTests   # starts SQL Server 2022 in Docker
cd web; npm test; npm run typecheck
```

Without Docker, point the integration tests at a SQL Server you own: `$env:AMS_TEST_SQL_OWNER = "Server=localhost;User Id=sa;Password=...;TrustServerCertificate=true"`. Each run creates a fresh `AMS_IT_xxxx` database.

## Repository layout

```text
src/Host/Ams.Api                 API host: composes modules and the request pipeline
src/Host/Ams.DbMigrator          Applies /database scripts, creates the API login, seeds tenants
src/BuildingBlocks/              Shared kernel, data access (stored procedure executor), logging, web pipeline
src/Modules/<Module>/            Platform, Configuration, Asset, Maintenance, Audit, Reporting: Api, Application, Domain, Infrastructure, Contracts
web/                             React app (Vite); built into the API's wwwroot for production
database/Migrations/             Run-once scripts: schemas, tables, types, Row-Level Security, seed data
database/Procedures/<Schema>/    Stored procedures (CREATE OR ALTER), re-applied on every deployment
tests/                           Unit, architecture and integration tests
deploy/                          Dockerfiles and docker-compose
deploy/windows/                  publish, migrate, IIS install and backup scripts
```

## Key conventions

- **Stored procedures only.** Code calls `IStoredProcedureExecutor` with a schema-qualified procedure name; it never sends SQL text. Tenant-scoped procedures receive `@TenantId`, `@UserId` and `@CorrelationId` automatically and must declare them.
- **Business errors from SQL** use `THROW <number>, 'CODE|Message', 1`: 50001-50999 validation (400), 51000-51999 not found (404), 52000-52999 conflict (409), 53000-53999 forbidden (403).
- **Tenant isolation.** The API writes the tenant from the signed JWT into `SESSION_CONTEXT` (read-only) on every connection. Row-Level Security filters and blocks every tenant table. To query tenant data in SSMS, run `EXEC sp_set_session_context 'TenantId', 1;` first.
- **Least privilege.** The API login (`ams_app`, role `AmsAppRole`) can only execute procedures. It has no table access and cannot run the `Admin` provisioning procedures.
- **One correlation ID per user action** flows from the `X-Correlation-Id` header into Serilog, `Logging.ApiExecutionLog`, `Logging.DbExecutionLog`, `Logging.SecurityEventLog` and business audit rows.
- **Module boundaries** are enforced by `Ams.ArchitectureTests`: modules may only use each other's `Contracts` project.
