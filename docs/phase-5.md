# Phase 5: Maintenance and tickets

Phase 5 adds preventive maintenance plans that create work orders on schedule, corrective work orders, and a service desk for tickets with SLA targets, a configurable workflow, escalation, comments, attachments and root-cause notes. Each asset gets a "Maintenance and tickets" tab with its counts, downtime and cost.

Karam asked for all remaining phases to be built in one go and reviewed at the end, so the choices below were made with the standard option and are listed for that review.

## Decisions to review

| # | Decision | Why |
| --- | --- | --- |
| 1 | Plans run Daily, Weekly, Monthly, Quarterly or Yearly, every N periods, from a start date. A work order is created "lead days" before each due date by a background job every 15 minutes (`MaintenanceJobs:IntervalMinutes`). | Standard PM scheduling; the job is idempotent (one work order per plan and due date). |
| 2 | If the job was off for a while, only the latest missed occurrence is created, not one per missed period. | Avoids a flood of stale work orders after downtime. |
| 3 | Dates use the server's UTC day. | Single-region install; per-organisation time zones can follow. |
| 4 | Work orders do not change the asset's status. Moving an asset to In repair stays a deliberate asset step. | Many PM tasks happen while the asset is in use. |
| 5 | Completing a work order needs every checklist item ticked. Technicians act only on work orders assigned to them; managers (`Maintenance.WorkOrders.Manage`) can act on any. | Proves the checklist was followed and keeps accountability. |
| 6 | Ticket workflow New → Assigned → In progress → On hold → Resolved → Closed, with reopen from Resolved or Closed. An organisation can tick its own allowed steps; fixed rules: nothing returns to New, Closed only from Resolved, resolving needs a description of the fix, starting work needs an assignee. Without a custom set, the built-in workflow applies. | Configurable as asked, without letting a setting break SLA reporting. |
| 7 | SLA targets per priority on a 24×7 clock. Built-in defaults: Critical 30 min / 4 h, High 1 h / 8 h, Medium 4 h / 24 h, Low 8 h / 3 days (response / resolution). Time on hold does not count. Changing priority recalculates targets from when the ticket was raised. | Common service-desk defaults; business-hours calendars can follow. |
| 8 | Auto-escalation: level 1 when a response or resolution target is missed, level 2 when the resolution target is missed by half its window again. The category's escalation contact is recorded. Agents can also escalate by hand up to level 3. Alerts are shown in the app; no email yet. | Email needs an SMTP decision from you. |
| 9 | People with only `Ticket.Tickets.Raise` see the tickets they raised, can comment, and can close or reopen their own tickets. Internal notes are visible only to the service team. | Self-service for staff without exposing the desk queue. |
| 10 | A category can have a default assignee (new tickets start as Assigned) and default priority. | Routes tickets without a dispatcher. |

## What it includes

| Area | Delivered |
| --- | --- |
| Database (`0013_Maintenance_Tickets.sql`) | `Maintenance.Plan`, `Maintenance.WorkOrder`, `Ticket.Category`, `Ticket.SlaPolicy`, `Ticket.WorkflowTransition`, `Ticket.Ticket`, `Ticket.TicketComment`, `Ticket.TicketEvent`, all under row-level security; numbers `WO-{YYYY}-{N}` and `TKT-{YYYY}-{N}`; permissions `Maintenance.WorkOrders.Read/Manage/Execute`, `Maintenance.Plans.Manage`, `Ticket.Tickets.Raise/Read/Work`, `Ticket.Settings.Manage`. |
| Procedures | Plans (list, get with the next dates, save, generate due), work orders (search, get, create, act: save, assign, start, hold, complete, cancel), tickets (create, search, get with allowed next steps, change status, assign, update, escalate, auto-escalate, comment, activity), settings, dashboards, asset summary. Every change writes the business audit log. |
| API | `/maintenance/plans`, `/maintenance/work-orders`, `/maintenance/dashboard`, `/maintenance/assets/{tag}/summary`, `/tickets` (with `/dashboard`, `/categories`, `/settings`, `/{no}/assign`, `/status`, `/escalate`, `/activity`, `/comments`, `/work-order`, `/documents`). |
| Screens | Work orders (KPIs, my work, active, overdue), work order page (checklist, costs, downtime, files, history), maintenance plans with checklist editor and "create next work order now", service desk (KPIs, assigned to me, unassigned, SLA breached), ticket page (conversation with internal notes, resolve with root cause, reopen, assign, escalate, create work order, SLA panel), desk settings (categories, SLA targets, workflow matrix), asset "Maintenance and tickets" tab. |
| Tests | Integration: plan generation and idempotency, work order permissions and checklist rule, ticket lifecycle with SLA and reopen, reporter limits, escalation. Unit: schedule and workflow rules. |

## Also fixed

- The asset label style used the class name `label`, which also styled every form field label with a dashed box since Phase 4. It is now `asset-label`.
