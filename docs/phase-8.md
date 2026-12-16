# Phase 8: Testing and deployment

Phase 8 makes AMS ready to install on a server: one site that serves both the app and the API, scripts to publish, migrate, install on IIS and back up, and a final test pass.

Karam asked for all remaining phases to be built in one go and reviewed at the end, so the choices below were made with the standard option and are listed for that review.

## Decisions to review

| # | Decision | Why |
| --- | --- | --- |
| 1 | In production the API serves the built web app from `wwwroot`, so AMS is one site at one address. Development keeps Vite on :5173. | The sign-in cookie stays first-party, no CORS setup, one thing to install and monitor. |
| 2 | Windows hosting is IIS with the ASP.NET Core Hosting Bundle (`deploy/windows/install-iis.ps1`). Docker Compose stays available for Linux or test machines. | IIS is the usual choice on Windows Server and already handles HTTPS certificates. |
| 3 | Secrets (database password, token signing key) are stored as IIS app pool environment variables, which only administrators can read, not in files in the site folder. The signing key is generated at install. | Keeps secrets out of the site folder and out of backups of it. |
| 4 | HTTPS is required for use from other machines. Browsers keep the Secure sign-in cookie only on HTTPS or localhost. The installer warns when no certificate is given. | Sessions and passwords must not cross the network in plain text. |
| 5 | Security headers on every response: a content security policy (scripts only from AMS), no framing, no MIME sniffing, a strict referrer policy, and camera allowed only for AMS itself (for the audit scanner). | Standard protection against injected scripts and clickjacking. |
| 6 | Fonts ship with the app instead of loading from Google Fonts. | Works on intranets with no internet access, and makes no third-party requests. |
| 7 | Each page downloads the first time it is opened. The first load is about 100 kB compressed, and later releases are picked up at once because index.html is never cached. | Faster first load as the app grows. |
| 8 | On screens narrower than 860px the side menu becomes a drawer opened from a menu button. | Phones and tablets could not reach the menu before. |
| 9 | Fix: page reloads and sign-outs no longer count against the sign-in limit. The sign-in limit is now 30 a minute per network address (was 10), with the existing lockout after 5 failed passwords per account. | Offices often share one network address, so the old setting could lock everyone out after a few reloads. |
| 10 | Backups: nightly full database backup with checksum verification plus a zip of uploaded documents, keeping 14 days (`backup.ps1`, scheduled with Task Scheduler because SQL Server Express has no SQL Agent). Copy the backup folder off the server. | Simple and works on every SQL Server edition. |

## Install on a Windows server

From the repository on a build machine (needs .NET 10 SDK and Node.js 22):

```powershell
.\deploy\windows\publish.ps1 -RunTests          # makes publish\AMS-<date>-<commit>
```

Copy that folder to the server and, in PowerShell as Administrator, from inside it:

```powershell
# First install
.\migrate.ps1 -SqlServer 'localhost\SQLEXPRESS' -CreateAppLogin -SeedTenant -TenantCode ACME -TenantName 'Acme Ltd'
.\install-iis.ps1 -SqlServer 'localhost\SQLEXPRESS' -HostName ams.company.local -CertificateThumbprint '<thumbprint>'

# Every later release
.\migrate.ps1 -SqlServer 'localhost\SQLEXPRESS'
.\install-iis.ps1 -Update
```

Passwords are asked for at the prompt and are never shown or written to files. During an update IIS shows "AMS is being updated" for the few seconds the files take to copy, and the script checks `/health/ready` at the end.

## What it includes

| Area | Delivered |
| --- | --- |
| Hosting | `WebAppHosting.cs`: app files with long caching for bundles, deep-link fallback that never catches `/api` or `/health`, security headers. |
| Scripts | `deploy/windows/publish.ps1`, `migrate.ps1`, `install-iis.ps1`, `backup.ps1`; Docker image now includes the web app and keeps documents on a volume. |
| Web | Pages loaded on demand, phone menu, bundled fonts. |
| Tests | Integration: app files, deep links and headers; API and health paths never return the app; page reloads not limited by the sign-in limit. Web unit tests for report formatting. |
| Test pass | Unit 169, architecture 13, integration 83, web 21: all passing. A browser walk-through of the production build (desktop and phone) showed no errors and no content blocked by the security policy. |

## Not verified here

- The Docker image could not be built in the build sandbox because Docker Hub rate-limited the download of the Node.js base image. `NODE_IMAGE` can point at a mirror.
- The PowerShell scripts were syntax-checked but not run on Windows yet. They will be run on Karam's PC during the install.
