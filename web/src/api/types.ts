export interface ApiErrorItem {
  code: string;
  message: string;
  field?: string | null;
}

export interface ApiEnvelope<T> {
  success: boolean;
  data: T | null;
  errors: ApiErrorItem[];
  meta: { correlationId?: string; page?: number; pageSize?: number; total?: number };
}

export interface PagedList<T> {
  items: T[];
  page: number;
  pageSize: number;
  total: number;
}

export interface AuthenticatedUser {
  userId: string;
  userName: string;
  displayName: string;
  tenantCode: string;
  tenantName: string;
  mustChangePassword?: boolean;
}

export interface WebSession {
  accessToken: string;
  accessTokenExpiresAt: string;
  user: AuthenticatedUser;
}

export interface CurrentUser {
  profile: {
    displayName: string; userName: string; email?: string | null; tenantName: string; roles: { code: string; name: string }[];
    /** Effective values: the user's own, otherwise the organisation's. */
    languageCode?: string; currencyCode?: string | null; timeZone?: string | null;
    defaultScreen?: string | null; locationCode?: string | null;
  };
  permissions: string[];
}

export type FieldTypeCode =
  | 'text' | 'textarea' | 'number' | 'decimal' | 'date' | 'datetime'
  | 'boolean' | 'dropdown' | 'multiselect' | 'email' | 'phone';

export interface FieldTypeInfo {
  code: FieldTypeCode;
  name: string;
  dataType: string;
  sortOrder: number;
}

export interface FieldRules {
  minLength?: number | null;
  maxLength?: number | null;
  min?: number | null;
  max?: number | null;
  pattern?: string | null;
  patternMessage?: string | null;
  allowedValues?: string[] | null;
  minDate?: string | null;
  maxDate?: string | null;
  maxItems?: number | null;
}

export interface FieldCondition {
  field: string;
  in: string[];
}

export interface FormField {
  code: string;
  label: string;
  type: FieldTypeCode;
  section?: string | null;
  sortOrder: number;
  required?: boolean;
  unique?: boolean;
  searchable?: boolean;
  hidden?: boolean;
  placeholder?: string | null;
  helpText?: string | null;
  defaultValue?: string | null;
  lookupList?: string | null;
  rules?: FieldRules | null;
  requiredWhen?: FieldCondition | null;
  visibleWhen?: FieldCondition | null;
}

export interface FormSection {
  code: string;
  title: string;
  columns: number;
  sortOrder: number;
}

export interface FormDefinition {
  sections: FormSection[];
  fields: FormField[];
}

export interface FormSummary {
  code: string;
  name: string;
  description?: string | null;
  module: string;
  publishedVersionNo?: number | null;
  isActive: boolean;
  hasDraft: boolean;
  createdAt: string;
  modifiedAt: string;
}

export interface VersionSummary {
  versionNo: number;
  status: string;
  createdAt: string;
  modifiedAt: string;
  publishedAt?: string | null;
}

export interface FormDetails {
  form: FormSummary;
  versions: VersionSummary[];
}

export interface FormVersionDefinition {
  formCode: string;
  formName: string;
  formDescription?: string | null;
  module: string;
  versionNo: number;
  status: string;
  definition: FormDefinition;
  rowVersion: string;
  publishedAt?: string | null;
}

export interface LookupListSummary {
  code: string;
  name: string;
  isActive: boolean;
  itemCount: number;
  /** SYS_ master-data list (locations, departments, asset categories): read-only, kept on its own master screen. */
  isSystem?: boolean;
}

export interface LookupItem {
  code: string;
  label: string;
  sortOrder: number;
  isActive: boolean;
  /** Parent path in the master tree, for master-data lists. */
  hint?: string | null;
}

export interface LookupListDetails {
  code: string;
  name: string;
  isActive: boolean;
  items: LookupItem[];
  isSystem?: boolean;
  /** Too large to send whole (locations, departments): items are only the matches of q / codes. */
  serverSearch?: boolean;
}

export type RecordData = Record<string, unknown>;

export interface FormRecord {
  id: string;
  recordNo: string;
  formCode: string;
  formVersionNo: number;
  data: RecordData;
  createdAt: string;
  createdByName?: string | null;
  modifiedAt?: string | null;
  modifiedByName?: string | null;
  rowVersion: string;
}

export interface FormRecordChange {
  changeType: string;
  formVersionNo: number;
  oldData?: RecordData | null;
  newData?: RecordData | null;
  changedByName?: string | null;
  changedAt: string;
}
