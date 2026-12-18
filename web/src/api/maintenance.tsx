/** Shapes returned by the maintenance and ticket APIs, plus small display helpers. */

export const PRIORITIES = ['Critical', 'High', 'Medium', 'Low'] as const;
export const FREQUENCIES = ['Daily', 'Weekly', 'Monthly', 'Quarterly', 'Yearly'] as const;
export const SEVERITIES = [
  { code: 'S1', label: 'S1 · Outage' },
  { code: 'S2', label: 'S2 · Major' },
  { code: 'S3', label: 'S3 · Minor' },
  { code: 'S4', label: 'S4 · Cosmetic' },
];
export const TICKET_STATUSES = ['New', 'Assigned', 'InProgress', 'OnHold', 'Resolved', 'Closed'] as const;
export const WO_STATUSES = ['Open', 'InProgress', 'OnHold', 'Completed', 'Cancelled'] as const;

const LABELS: Record<string, string> = { InProgress: 'In progress', OnHold: 'On hold' };
export const label = (s: string) => LABELS[s] ?? s;

export function PriorityChip({ priority }: { priority: string }) {
  return <span className={`chip prio-${priority}`}>{priority}</span>;
}

export function StateChip({ status }: { status: string }) {
  return <span className={`chip state-${status}`}>{label(status)}</span>;
}

export function minutesText(m: number | null | undefined): string {
  if (m === null || m === undefined) return '';
  if (m < 60) return `${m} min`;
  if (m < 1440) return `${(m / 60).toFixed(m % 60 ? 1 : 0)} h`;
  return `${(m / 1440).toFixed(m % 1440 ? 1 : 0)} days`;
}

/** "in 3 h", "2 days late" relative to now. */
export function dueText(iso: string): { text: string; late: boolean } {
  const ms = new Date(/[zZ]|[+-]\d\d:\d\d$/.test(iso) ? iso : iso + 'Z').getTime() - Date.now();
  const late = ms < 0;
  const m = Math.round(Math.abs(ms) / 60_000);
  const t = minutesText(m);
  return { text: late ? `${t} late` : `in ${t}`, late };
}

export interface PlanListItem {
  code: string; name: string; assetTag: string; assetName: string; frequency: string; intervalCount: number; nextDueDate: string;
  leadDays: number; priority: string; assignedUserName?: string | null; assignedUserDisplayName?: string | null; isActive: boolean; openWorkOrders: number;
}

export interface PlanDetails extends Omit<PlanListItem, 'openWorkOrders'> {
  startDate: string; estimatedMinutes?: number | null; estimatedCost?: number | null; instructions?: string | null; checklistJson?: string | null;
  lastGeneratedAt?: string | null; createdAt: string; upcomingDates?: string | null; rowVersion: string;
}

export interface WorkOrderListItem {
  workOrderNo: string; workType: string; title: string; assetTag: string; assetName: string; priority: string; status: string; dueDate: string;
  assignedUserDisplayName?: string | null; planCode?: string | null; ticketNo?: string | null; isOverdue: boolean; totalCost: number; completedAt?: string | null;
}

export interface ChecklistLine { item: string; done: boolean; note?: string | null }

export interface WorkOrderDetails extends WorkOrderListItem {
  description?: string | null; assignedUserName?: string | null; planName?: string | null; startedAt?: string | null; downtimeMinutes?: number | null;
  laborCost?: number | null; partsCost?: number | null; otherCost?: number | null; checklistJson?: string | null; completionNotes?: string | null;
  createdByName?: string | null; createdAt: string; modifiedAt?: string | null; rowVersion: string; allowedActions: string[];
}

export interface MaintenanceDashboard {
  totals: { openCount: number; inProgressCount: number; onHoldCount: number; overdueCount: number; dueSoonCount: number; completedThisMonth: number;
    costThisMonth: number; downtimeMinutesThisMonth: number; activePlans: number; preventiveCompliancePercent?: number | null };
  months: { month: string; completed: number; cost: number; preventive: number; corrective: number }[];
  topAssets: { assetTag: string; assetName: string; workOrders: number; cost: number; downtimeMinutes: number }[];
}

export interface AssetMaintenanceSummary {
  totalTickets: number; openTickets: number; resolvedTickets: number; totalWorkOrders: number; openWorkOrders: number; completedWorkOrders: number;
  downtimeMinutes: number; maintenanceCost: number; lastMaintenanceAt?: string | null; nextPlannedDate?: string | null;
}

export interface TicketCategory {
  code: string; name: string; defaultPriority: string; defaultAssigneeUserName?: string | null; defaultAssigneeDisplayName?: string | null;
  escalationUserName?: string | null; escalationDisplayName?: string | null; description?: string | null; isActive: boolean; ticketCount: number; rowVersion: string;
}

export interface TicketSettings {
  sla: { priority: string; responseMinutes: number; resolutionMinutes: number; isDefault: boolean }[];
  workflow: { fromStatus: string; toStatus: string }[];
  isCustomWorkflow: boolean;
  clock: SlaClock;
}

/** When the SLA clock runs. Day 1 is Monday; times are HH:mm in the company time zone; holiday dates are yyyy-MM-dd. */
export interface SlaClock {
  mode: '24x7' | 'Working';
  days: { day: number; isWorking: boolean; startTime: string; endTime: string }[];
  holidays: { date: string; name: string }[];
}

export interface TicketListItem {
  ticketNo: string; title: string; categoryName: string; priority: string; severity: string; status: string; assetTag?: string | null; assetName?: string | null;
  reportedByName?: string | null; assignedUserDisplayName?: string | null; responseDueAt: string; resolutionDueAt: string; escalationLevel: number;
  responseBreached: boolean; resolutionBreached: boolean; createdAt: string; modifiedAt?: string | null;
}

export interface TicketDetails extends TicketListItem {
  description?: string | null; categoryCode: string; reportedByUserName?: string | null; assignedUserName?: string | null; escalatedToName?: string | null;
  firstRespondedAt?: string | null; resolvedAt?: string | null; closedAt?: string | null; onHoldSince?: string | null; onHoldMinutes: number; reopenCount: number;
  escalatedAt?: string | null; rootCause?: string | null; resolution?: string | null; rowVersion: string; isReporter: boolean; nextStatuses: string[]; canWork: boolean;
}

export interface TicketActivity {
  comments: { commentId: number; body: string; isInternal: boolean; authorName?: string | null; createdAt: string }[];
  events: { eventId: number; eventType: string; fromStatus?: string | null; toStatus?: string | null; fromUserName?: string | null; toUserName?: string | null; remarks?: string | null; byName?: string | null; createdAt: string }[];
}

export interface TicketDashboard {
  totals: { openCount: number; newCount: number; assignedCount: number; inProgressCount: number; onHoldCount: number; resolvedCount: number; unassignedCount: number;
    breachedCount: number; escalatedCount: number; openCritical: number; openHigh: number; openMedium: number; openLow: number; raised30Days: number; resolved30Days: number;
    avgResolutionHours?: number | null; slaCompliancePercent?: number | null; reopened30Days: number };
  trend: { day: string; raised: number; resolved: number }[];
  byCategory: { categoryName: string; openCount: number }[];
}

export function parseChecklist(json: string | null | undefined): ChecklistLine[] {
  if (!json) return [];
  try {
    const v = JSON.parse(json) as unknown;
    if (!Array.isArray(v)) return [];
    return v.map((x) => (typeof x === 'string' ? { item: x, done: false } : (x as ChecklistLine)));
  } catch {
    return [];
  }
}
