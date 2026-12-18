/** Shapes returned by the platform API: users, roles, settings, organisation masters, logs and tenants. */
import { api } from './client';

export interface UserListItem {
  publicId: string;
  userName: string;
  displayName: string;
  email?: string | null;
  isActive: boolean;
  isLockedOut: boolean;
  mustChangePassword: boolean;
  lastLoginAt?: string | null;
  departmentCode?: string | null;
  departmentName?: string | null;
  roles?: string | null;
}

export interface RoleRef { code: string; name: string }

export interface UserDetails {
  publicId: string;
  userName: string;
  displayName: string;
  email?: string | null;
  phone?: string | null;
  isActive: boolean;
  lastLoginAt?: string | null;
  isLockedOut: boolean;
  lockoutEndUtc?: string | null;
  mustChangePassword: boolean;
  passwordChangedAt?: string | null;
  createdAt: string;
  modifiedAt?: string | null;
  departmentCode?: string | null;
  departmentName?: string | null;
  locationCode?: string | null;
  locationName?: string | null;
  reportingManagerUserName?: string | null;
  reportingManagerName?: string | null;
  reportingManagerEmail?: string | null;
  /** The user's own values; null means the organisation's apply. */
  languageCode?: string | null;
  currencyCode?: string | null;
  timeZone?: string | null;
  defaultScreen?: string | null;
  organizationLanguageCode: string;
  organizationCurrencyCode?: string | null;
  organizationTimeZone?: string | null;
  rowVersion: string;
  roles: RoleRef[];
}

export interface SessionInfo {
  sessionId: string;
  startedAt: string;
  lastUsedAt: string;
  expiresAt: string;
  clientIp?: string | null;
  userAgent?: string | null;
  isCurrent: boolean;
}

export interface RoleListItem {
  code: string;
  name: string;
  description?: string | null;
  isAdministrator: boolean;
  isSystem: boolean;
  userCount: number;
  permissionCount: number;
  /** "ASSET:2,AUDIT:1": the role's level in each product. */
  productLevels?: string | null;
}

export interface RoleDetails {
  code: string;
  name: string;
  description?: string | null;
  isAdministrator: boolean;
  isSystem: boolean;
  rowVersion: string;
  /** Permissions given one by one, on top of the product levels. */
  permissions: string[];
  products: { product: string; level: number }[];
  users: { publicId: string; userName: string; displayName: string; isActive: boolean }[];
}

export interface PermissionInfo { code: string; module: string; description: string }

/** A product the organisation has, with each permission at the lowest level that gives it. */
export interface ProductLevels { code: string; name: string; description?: string | null; permissions: { code: string; level: number }[] }

/** Access levels in a product. A level gives its own permissions and those of the levels below. */
export const ACCESS_LEVELS = ['None', 'View', 'Use', 'Manage', 'Full'] as const;

/** A user's access once their roles are combined: for each product the highest level wins. */
export interface EffectiveAccess {
  isAdministrator: boolean;
  products: { productCode: string; productName: string; level: number; fromRoles?: string | null }[];
  extraPermissions: { permissionCode: string; description: string; fromRoles?: string | null }[];
}

export interface TenantSettings {
  timeZone: string;
  dateFormat: string;
  currencyCode: string;
  languageCode: string;
  passwordMinLength: number;
  passwordHistoryCount: number;
  maxFailedAttempts: number;
  lockoutMinutes: number;
  apiLogRetentionDays: number;
  securityLogRetentionDays: number;
  auditRetentionDays: number;
  rowVersion: string;
}

/** GET /platform/settings returns the values and the row version side by side; the screens use one flat object. */
type TenantSettingsResponse = { values: Omit<TenantSettings, 'rowVersion'>; rowVersion: string } | TenantSettings;
const flattenSettings = (data: TenantSettingsResponse): TenantSettings => ('values' in data ? { ...data.values, rowVersion: data.rowVersion } : data);

export async function getTenantSettings(): Promise<TenantSettings> {
  return flattenSettings(await api.get<TenantSettingsResponse>('/platform/settings'));
}

/** Saves the settings and returns them with the new row version, so a second save in a row is not refused. */
export async function saveTenantSettings(settings: TenantSettings): Promise<TenantSettings> {
  return flattenSettings(await api.put<TenantSettingsResponse>('/platform/settings', settings));
}

export type TreeMasterRoute = 'departments' | 'locations';

export interface TreeNode {
  code: string;
  name: string;
  depth: number;
  isActive: boolean;
  locationType?: string | null;
  address?: string | null;
  hasChildren: boolean;
  parentCode?: string | null;
  parentPath?: string | null;
}

export interface TreeNodeDetails {
  code: string;
  name: string;
  depth: number;
  isActive: boolean;
  locationType?: string | null;
  address?: string | null;
  parentCode?: string | null;
  parentName?: string | null;
  organizationCode?: string | null;
  organizationName?: string | null;
  extraJson?: string | null;
  hasChildren: boolean;
  createdAt: string;
  modifiedAt?: string | null;
  rowVersion: string;
}

export interface OrganizationItem {
  code: string;
  name: string;
  isActive: boolean;
  extraJson?: string | null;
  departmentCount: number;
  locationCount: number;
  rowVersion: string;
}

export interface ImportProblem { rowNo: number; code?: string | null; message: string }
export interface ImportResult { inserted: number; updated: number; saved: boolean; problems: ImportProblem[] }
export interface MasterFormLink { masterType: string; formCode: string; formName?: string | null; publishedVersionNo?: number | null }

export interface TenantUsage { activeUsers: number; departments: number; locations: number; formRecords: number; lastSignInAt?: string | null }
export interface TenantSummary { tenantId: number; code: string; name: string; status: number; createdAt: string; modifiedAt?: string | null; usage?: TenantUsage | null }

export interface LogPage<T> { items: T[]; nextCursor: number | null; fromUtc: string; toUtc: string }

export interface ApiLogRow {
  id: number; requestAt: string; userName?: string | null; httpMethod: string; path: string; apiName: string;
  module?: string | null; statusCode: number; isSuccess: boolean; durationMs: number; errorCode?: string | null;
  errorMessage?: string | null; clientIp?: string | null; correlationId: string;
}

export interface DbLogRow {
  id: number; startedAt: string; userName?: string | null; procedureName: string; apiIdentifier?: string | null;
  durationMs: number; rowsAffected?: number | null; isSuccess: boolean; sqlErrorNumber?: number | null;
  errorMessage?: string | null; correlationId: string;
}

export interface SecurityEventRow {
  id: number; occurredAt: string; userName?: string | null; eventType: string; isSuccess: boolean;
  detail?: string | null; clientIp?: string | null; userAgent?: string | null; correlationId?: string | null;
}

export interface AuditRow {
  id: number; changedAt: string; userName?: string | null; module: string; entityType: string; entityId: string;
  action: string; changedFields?: string | null; oldValues?: string | null; newValues?: string | null; correlationId?: string | null;
}

export interface RetentionStatus {
  settings: { timeZone: string; apiLogRetentionDays: number; securityLogRetentionDays: number; auditRetentionDays: number; lastRunDate?: string | null };
  recentRuns: { runDate: string; startedAt: string; endedAt?: string | null; apiRows: number; dbRows: number; clientRows: number; securityRows: number; auditRows: number; status: string; errorMessage?: string | null }[];
}

export interface RequestTrace {
  apiCalls: { apiExecutionLogId: number; apiName: string; httpMethod: string; path: string; statusCode: number; durationMs: number; requestAt: string; requestPayload?: string | null; errorCode?: string | null; errorMessage?: string | null }[];
  databaseCalls: { dbExecutionLogId: number; procedureName: string; startedAt: string; durationMs: number; rowsAffected?: number | null; isSuccess: boolean; errorMessage?: string | null }[];
  auditEntries: { businessAuditLogId: number; module: string; entityType: string; entityId: string; action: string; changedFields?: string | null; oldValues?: string | null; newValues?: string | null; changedAt: string }[];
  securityEvents: { securityEventLogId: number; eventType: string; isSuccess: boolean; userName?: string | null; detail?: string | null; occurredAt: string }[];
  clientLogs: { clientLogId: number; level: string; message: string; url?: string | null; occurredAt: string }[];
}

/** Formats a UTC timestamp from the API in the browser's local time. */
export function localTime(iso: string | null | undefined): string {
  if (!iso) return '';
  const d = new Date(/[zZ]|[+-]\d\d:\d\d$/.test(iso) ? iso : iso + 'Z');
  return d.toLocaleString(undefined, { year: 'numeric', month: 'short', day: '2-digit', hour: '2-digit', minute: '2-digit', second: '2-digit' });
}

/** Builds a query string, leaving out empty values. */
export function qs(params: Record<string, string | number | boolean | null | undefined>): string {
  const p = new URLSearchParams();
  for (const [k, v] of Object.entries(params)) {
    if (v === null || v === undefined || v === '' || v === false) continue;
    p.set(k, String(v));
  }
  const s = p.toString();
  return s ? `?${s}` : '';
}

/** A fixed status type (Allotted, Unallotted, Discarded). Cannot be added or changed. */
export interface StatusTypeItem {
  code: string;
  name: string;
  description: string;
  sortOrder: number;
  statusCount: number;
}

export interface BrandItem {
  code: string; name: string; description?: string | null; isActive: boolean; modelCount: number;
  changedBy?: string | null; changedAt?: string | null; rowVersion: string;
}

export interface TaxGroupItem {
  code: string; name: string; isActive: boolean; rateCount: number; changedBy?: string | null; changedAt?: string | null; rowVersion: string;
}

export interface TaxRateItem {
  code: string; name: string; ratePercent: number; taxGroupCode: string; taxGroupName: string; isActive: boolean;
  changedBy?: string | null; changedAt?: string | null; rowVersion: string;
}

export interface ModelItem {
  code: string; name: string; brandCode?: string | null; brandName?: string | null; categoryCode?: string | null; categoryName?: string | null; modelNumber?: string | null;
  description?: string | null; isActive: boolean; changedBy?: string | null; changedAt?: string | null; rowVersion: string;
}

export interface StatusItem {
  code: string;
  name: string;
  parentCode?: string | null;
  parentName?: string | null;
  statusTypeCode: string;
  statusTypeName: string;
  description?: string | null;
  sortOrder: number;
  isActive: boolean;
  /** Empty: the status applies to every category. */
  categoryCodes: string[];
  changedBy?: string | null;
  changedAt?: string | null;
  rowVersion: string;
}

/** One row of the location or department table view. */
export interface TreeTableRow {
  code: string;
  name: string;
  parentCode?: string | null;
  parentName?: string | null;
  depth: number;
  isActive: boolean;
  locationType?: string | null;
  address?: string | null;
  hasChildren: boolean;
  changedBy?: string | null;
  changedAt?: string | null;
}
