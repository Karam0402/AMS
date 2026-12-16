/** Shapes returned by the asset audit API, plus small display helpers. */

export const CAMPAIGN_STEPS = ['Planned', 'InProgress', 'Verified', 'DiscrepancyFound', 'UnderReview', 'Approved', 'Closed'] as const;
export const SCOPE_TYPES = [
  { code: 'All', label: 'Every asset' },
  { code: 'Location', label: 'A location' },
  { code: 'Department', label: 'A department' },
  { code: 'Category', label: 'A category' },
  { code: 'Employee', label: "An employee's assets" },
  { code: 'Assets', label: 'A list of assets' },
] as const;
export const CONDITIONS = ['New', 'Good', 'Fair', 'Poor', 'Damaged'] as const;

const LABELS: Record<string, string> = {
  InProgress: 'In progress', DiscrepancyFound: 'Discrepancy found', UnderReview: 'Under review',
  AssetUpdated: 'Asset record updated', SentToRepair: 'Sent to repair', MarkedLost: 'Marked lost', Registered: 'Registered', Accepted: 'Accepted',
  WrongLocation: 'Wrong location', WrongOwner: 'Wrong owner', OutOfScope: 'Not expected here', Duplicate: 'Duplicate tag',
};
export const auditLabel = (s: string) => LABELS[s] ?? s;

const STEP_LABELS: Record<string, string> = {
  Start: 'Start counting', Submit: 'Submit count', Review: 'Start review', Approve: 'Approve', Recount: 'Send back for recount', Close: 'Close', Cancel: 'Cancel campaign',
};
export const stepLabel = (s: string) => STEP_LABELS[s] ?? s;

export function CampaignChip({ status }: { status: string }) {
  return <span className={`chip audit-${status}`}>{auditLabel(status)}</span>;
}

export interface CampaignListItem {
  code: string; name: string; scopeType: string; scopeCode?: string | null; plannedStart: string; plannedEnd: string; status: string;
  totalItems: number; countedItems: number; discrepancies: number; auditorCount: number; isAuditor: boolean; isOverdue: boolean;
}

export interface CampaignDetails {
  code: string; name: string; scopeType: string; scopeCode?: string | null; scopeName?: string | null; scopeTagsJson?: string | null;
  plannedStart: string; plannedEnd: string; instructions?: string | null; checklistJson?: string | null; status: string;
  startedAt?: string | null; submittedAt?: string | null; approvedAt?: string | null; approvedByName?: string | null; closedAt?: string | null;
  lastRemarks?: string | null; createdByName?: string | null; createdAt: string; isAuditor: boolean;
  totalItems: number; pendingItems: number; foundItems: number; missingItems: number; unregisteredItems: number; outOfScopeItems: number;
  locationMismatches: number; ownerMismatches: number; damagedItems: number; duplicateItems: number; discrepancies: number; unresolvedDiscrepancies: number;
  auditors: { userName: string; displayName: string; scannedItems: number }[];
  nextSteps: string[]; canCount: boolean; canReconcile: boolean; canEdit: boolean; rowVersion: string;
}

export interface AuditItem {
  itemId: number; assetTag?: string | null; assetName?: string | null; serialNumber?: string | null; categoryName?: string | null; assetStatus?: string | null;
  inScope: boolean; result: string; scannedCode?: string | null; description?: string | null;
  expectedLocationCode?: string | null; expectedLocationName?: string | null; expectedDepartmentName?: string | null; expectedUserName?: string | null;
  foundLocationCode?: string | null; foundLocationName?: string | null; foundUserName?: string | null; foundUserDisplayName?: string | null;
  condition?: string | null; scanCount: number; checklistJson?: string | null; notes?: string | null;
  locationMismatch: boolean; ownerMismatch: boolean; isDamaged: boolean; hasDiscrepancy: boolean;
  scannedByName?: string | null; scannedAt?: string | null; resolution?: string | null; resolutionNotes?: string | null; resolvedByName?: string | null; resolvedAt?: string | null;
}

export interface ScanOutcome { outcome: 'Verified' | 'AlreadyScanned' | 'Duplicate' | 'OutOfScope' | 'Unregistered'; itemId: number; item?: AuditItem | null }

export interface AuditDashboard {
  totals: { plannedCount: number; inProgressCount: number; awaitingReviewCount: number; completedLast12Months: number; overdueCount: number;
    assetsAudited: number; accuracyPercent?: number | null; notVerifiedIn12Months: number; activeAssets: number };
  discrepancies: { kind: string; items: number }[];
  active: { code: string; name: string; status: string; plannedEnd: string; totalItems: number; countedItems: number; discrepancies: number }[];
}

export interface AssetAuditHistoryItem {
  code: string; name: string; status: string; result: string; inScope: boolean; condition?: string | null; foundLocationName?: string | null;
  locationMismatch: boolean; ownerMismatch: boolean; isDamaged: boolean; hasDiscrepancy: boolean; resolution?: string | null; scannedAt?: string | null; scannedByName?: string | null;
}

/** The discrepancy kinds of one item, for tags in lists. */
export function issues(i: Pick<AuditItem, 'result' | 'inScope' | 'locationMismatch' | 'ownerMismatch' | 'isDamaged'> & { scanCount?: number }): string[] {
  const out: string[] = [];
  if (i.result === 'Missing') out.push('Missing');
  if (i.result === 'Unregistered') out.push('Unregistered');
  if (!i.inScope && i.result === 'Found') out.push('OutOfScope');
  if (i.locationMismatch) out.push('WrongLocation');
  if (i.ownerMismatch) out.push('WrongOwner');
  if (i.isDamaged) out.push('Damaged');
  if ((i.scanCount ?? 0) > 1) out.push('Duplicate');
  return out;
}

export function IssueTags({ item }: { item: AuditItem }) {
  const list = issues(item);
  if (list.length === 0) return item.result === 'Found' ? <span className="chip audit-ok">Verified</span> : null;
  return <span className="tags">{list.map((k) => <span key={k} className="chip audit-issue">{auditLabel(k)}</span>)}</span>;
}

export function progress(counted: number, total: number) {
  return total === 0 ? 0 : Math.round((100 * counted) / total);
}

export function ProgressBar({ counted, total }: { counted: number; total: number }) {
  const pct = progress(counted, total);
  return (
    <div className="progress" role="progressbar" aria-valuenow={pct} aria-valuemin={0} aria-valuemax={100} aria-label={`${counted} of ${total} counted`}>
      <div className="progress-fill" style={{ width: `${pct}%` }} />
    </div>
  );
}

export function parseList(json: string | null | undefined): string[] {
  if (!json) return [];
  try {
    const v = JSON.parse(json) as unknown;
    return Array.isArray(v) ? v.map(String) : [];
  } catch {
    return [];
  }
}
