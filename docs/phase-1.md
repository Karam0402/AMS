# Phase 1: Foundation

Phase 1 delivers the running skeleton that every later module builds on: the solution structure, shared building blocks, the Core, Security and Logging database schemas with Row-Level Security, sign-in with JWT and refresh tokens, permission-based authorization, and end-to-end logging.

## What is included

| Area | Delivered |
| --- | --- |
| Solution | `AMS.slnx`, central package management, warnings as errors, .NET 10 |
| Data access | `IStoredProcedureExecutor` (Dapper): procedure names only, typed parameters, injected tenant/user/correlation, per-request connection with `SESSION_CONTEXT`, unit of work, SQL error translation, DB execution logging |
| Web pipeline | Correlation ID, global exception handler with standard envelope, JWT authentication, permission policies (`perm:Module.Resource.Action`), secure-by-default fallback policy, URL API versioning (`/api/v1`), rate limiting, FluentValidation filter, OpenAPI + Swagger UI, health checks |
| Logging | Serilog structured logs; API and DB execution logs queued in memory and bulk-written through table-valued parameters; masking of passwords, tokens and keys; immutable security and business audit tables |
| Database | Schemas for all nine modules plus `Admin`; Core (Tenant, Organization, Location, Department, NumberSequence, OutboxMessage), Security (UserAccount, Role, Permission, RolePermission, UserRole, RefreshToken), Logging (ApiExecutionLog, DbExecutionLog, BusinessAuditLog, SecurityEventLog, ClientLog); Row-Level Security policy; `AmsAppRole` with EXECUTE only; 17 stored procedures |
| Platform module | Login, refresh with rotation and reuse detection, logout, lockout after 5 failures, `/me`, paged user list, correlation trace viewer, client log intake, `IUserDirectory` contract |
| Migrator | Creates the database, applies migrations and procedures, creates the API login, seeds tenants |
| Tests | 55 unit, 8 architecture, 20 integration tests against real SQL Server 2022 (tenant isolation, least privilege, lockout, token reuse, masking, immutability, sequence concurrency) |
| Delivery | Dockerfiles, docker-compose stack, GitHub Actions CI |

## API endpoints

| Method | Route | Permission |
| --- | --- | --- |
| POST | `/api/v1/auth/login` | anonymous, rate limited |
| POST | `/api/v1/auth/refresh` | anonymous, rate limited |
| POST | `/api/v1/auth/logout` | anonymous, rate limited |
| GET | `/api/v1/me` | signed in |
| GET | `/api/v1/platform/users?search=&page=&pageSize=` | `Platform.Users.Read` |
| GET | `/api/v1/platform/logs/trace/{correlationId}` | `Platform.Logs.Read` |
| POST | `/api/v1/client-logs` | signed in |
| GET | `/health/live`, `/health/ready` | anonymous |

## Changes from the architecture document

- **No MediatR.** It now needs a commercial licence for many companies, so application services are plain interfaces resolved by DI. Validation, logging and transactions are handled by the endpoint filter, middleware and `IUnitOfWork` instead of MediatR behaviours.
- **No separate Worker host yet.** The execution log writer runs as a hosted service inside the API. The Worker host (Hangfire, outbox dispatcher, schedules) arrives in Phase 5 when there are jobs to run.
- **No frontend yet.** The React app starts in Phase 2 with the Form Builder and dynamic form renderer.
- **Refresh tokens carry the tenant ID as a prefix** (`{tenantId}.{secret}`) so the API can open a tenant-scoped connection before looking the token up. Only the SHA-256 hash is stored.

## Next: Phase 2, Dynamic Configuration Engine

Form metadata tables and procedures, versioned publishing, the Form Builder UI, the dynamic form renderer, the approved stored procedure registry, and the Dynamic API configuration engine and executor. A Phase 2 design note will be shared for approval before any code is written.
