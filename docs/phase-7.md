# Phase 7: Reporting

Phase 7 adds a home dashboard and a report catalog. Every report runs on screen with filters and downloads as Excel, PDF or CSV using the same filters.

Karam asked for all remaining phases to be built in one go and reviewed at the end, so the choices below were made with the standard option and are listed for that review.

## Decisions to review

| # | Decision | Why |
| --- | --- | --- |
| 1 | Ten reports to start: asset register, assets by group (category, location, department or status), warranty expiry, asset movements, disposals, work orders, maintenance cost by asset, tickets, SLA compliance, and audit discrepancies. | Covers the reports named in the brief for each module built so far. |
| 2 | Reports are defined in code (a catalog of filters and columns, each backed by one stored procedure), not built by users. | Fast and safe on SQL Server. A user-built report designer can follow if needed. |
| 3 | Access: the new permission Reporting.Reports.View opens reports and the dashboard. Each report also needs read access to its module, so a service desk user sees only service desk reports. | Reports never show more than the module screens would. Limiting a user to their own assets (data scope) is not built in any module yet and would apply to reports too. |
| 4 | Limits: 500 rows on screen (up to 2,000 through the API), 100,000 rows for Excel and CSV, 10,000 rows for PDF. A note says when a result was cut. | Keeps the browser and the PDF engine responsive. |
| 5 | Excel files are real tables with a totals row, filters and frozen headers (ClosedXML, MIT licence). | Opens ready to sort and pivot. |
| 6 | PDF uses QuestPDF under its Community licence, which is free for organisations with under USD 1M annual revenue. Above that, a paid licence is needed or the engine can be swapped. Wide reports print on A3 landscape. | Best layout quality for .NET; licence needs your confirmation. |
| 7 | CSV is UTF-8 with a byte-order mark so Excel opens it correctly. Cells that start with = + - or @ are prefixed so they cannot run as formulas. | Protects against CSV formula injection. |
| 8 | Dates and times in reports are in UTC, and the header of every export says so. | One clear rule until per-organisation time zones are set up. |
| 9 | Location, department and category filters include everything below the chosen node. | Matches how the asset register filters work. |
| 10 | The home page for users with Reporting.Reports.View is the dashboard: asset counts and value, warranties ending, open and overdue work orders, maintenance cost, open and late tickets, audit accuracy, and 12-month trends. Every chart has a "Table" view and each tile links to its list. | One place to start the day; tables make the numbers readable without colour. |

## What it includes

| Area | Delivered |
| --- | --- |
| Database (`0015_Reporting.sql`) | Tree helpers for locations, departments and categories; permission Reporting.Reports.View. |
| Procedures | `Reporting.usp_AssetRegister`, `usp_AssetSummary`, `usp_WarrantyExpiry`, `usp_Movements`, `usp_Disposals`, `usp_WorkOrders`, `usp_MaintenanceCost`, `usp_Tickets`, `usp_SlaCompliance`, `usp_AuditDiscrepancies`, `usp_Overview`, `usp_ReportHeader`. |
| API | `GET /reports` (catalog), `/reports/overview`, `/reports/{key}?filters&limit`, `/reports/{key}/export?format=xlsx|pdf|csv&filters`. |
| Screens | Dashboard with stat tiles and charts (assets by status, top categories, tickets raised and resolved, maintenance cost, assets added); Reports page with catalog, filters kept in the address bar (so a report can be bookmarked or shared), preview table with totals, and download buttons. |
| Tests | Integration: running reports with filters and exporting Excel, PDF and CSV; bad filters and formats rejected; reports follow module permissions; dashboard counts and 12 months. Row-level security keeps every report inside its organisation, as in other modules. Unit: date defaults, filter binding and validation, catalog consistency. |
