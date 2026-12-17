/** Shapes returned by the asset API. */

export interface CategoryItem {
  code: string;
  name: string;
  parentCode?: string | null;
  depth: number;
  usefulLifeMonths?: number | null;
  description?: string | null;
  isActive: boolean;
  assetCount: number;
  changedBy?: string | null;
  changedAt?: string | null;
  rowVersion: string;
}

export interface AssetTypeItem {
  code: string;
  name: string;
  categoryCode: string;
  categoryName: string;
  formCode?: string | null;
  description?: string | null;
  isActive: boolean;
  assetCount: number;
  rowVersion: string;
}

export interface VendorItem {
  code: string;
  name: string;
  contactName?: string | null;
  email?: string | null;
  phone?: string | null;
  /** Government registration no. 1 (for example GSTIN). */
  taxNumber?: string | null;
  registrationNo2?: string | null;
  registrationNo3?: string | null;
  addressLine1?: string | null;
  addressLine2?: string | null;
  city?: string | null;
  state?: string | null;
  postalCode?: string | null;
  country?: string | null;
  rating?: number | null;
  isCustomer: boolean;
  showInTicketReportedBy: boolean;
  createUser: boolean;
  amount?: number | null;
  locationCode?: string | null;
  locationName?: string | null;
  notes?: string | null;
  isActive: boolean;
  assetCount: number;
  changedBy?: string | null;
  changedAt?: string | null;
  rowVersion: string;
}

export const VENDOR_RATINGS: { value: number; label: string }[] = [
  { value: 5, label: '5 · Excellent' }, { value: 4, label: '4 · Good' }, { value: 3, label: '3 · Average' }, { value: 2, label: '2 · Poor' }, { value: 1, label: '1 · Very poor' },
];

export interface AssetListItem {
  assetTag: string;
  name: string;
  categoryName: string;
  typeName?: string | null;
  serialNumber?: string | null;
  status: AssetStatus;
  statusCode?: string | null;
  statusName?: string | null;
  statusTypeCode?: string | null;
  condition: string;
  brandName?: string | null;
  modelName?: string | null;
  vendorName?: string | null;
  currencyCode?: string | null;
  locationCode?: string | null;
  locationName?: string | null;
  departmentName?: string | null;
  assignedUserDisplayName?: string | null;
  warrantyExpiry?: string | null;
  purchaseCost?: number | null;
  createdAt: string;
}

export interface AssetDetails {
  assetTag: string;
  name: string;
  categoryCode: string;
  categoryName: string;
  typeCode?: string | null;
  typeName?: string | null;
  classification: string;
  serialNumber?: string | null;
  manufacturer?: string | null;
  model?: string | null;
  description?: string | null;
  status: AssetStatus;
  statusCode?: string | null;
  statusName?: string | null;
  statusTypeCode?: string | null;
  condition: string;
  locationCode?: string | null;
  locationName?: string | null;
  departmentCode?: string | null;
  departmentName?: string | null;
  assignedUserName?: string | null;
  assignedUserDisplayName?: string | null;
  assignedAt?: string | null;
  vendorCode?: string | null;
  vendorName?: string | null;
  purchaseDate?: string | null;
  purchaseCost?: number | null;
  currencyCode?: string | null;
  invoiceNumber?: string | null;
  purchaseOrderNo?: string | null;
  warrantyStart?: string | null;
  warrantyExpiry?: string | null;
  warrantyNotes?: string | null;
  extraJson?: string | null;
  formCode?: string | null;
  brandCode?: string | null;
  brandName?: string | null;
  modelCode?: string | null;
  modelName?: string | null;
  latitude?: number | null;
  longitude?: number | null;
  cwipInvoiceId?: string | null;
  invoiceDate?: string | null;
  capitalizationPrice?: number | null;
  capitalizationDate?: string | null;
  endOfLife?: string | null;
  depreciationPercent?: number | null;
  accumulatedDepreciation?: number | null;
  scrapValue?: number | null;
  incomeTaxDepreciationPercent?: number | null;
  remarks?: string | null;
  warrantyVendorCode?: string | null;
  warrantyVendorName?: string | null;
  amcVendorCode?: string | null;
  amcVendorName?: string | null;
  amcStart?: string | null;
  amcEnd?: string | null;
  insuranceStart?: string | null;
  insuranceEnd?: string | null;
  parentAssetTag?: string | null;
  parentAssetName?: string | null;
  /** JSON array of { assetTag, name }: the linked (child) assets. */
  linkedAssetsJson?: string | null;
  /** The asset photo (newest Image document). */
  imageDocumentId?: string | null;
  disposedAt?: string | null;
  disposalMethod?: string | null;
  disposalValue?: number | null;
  createdAt: string;
  modifiedAt?: string | null;
  rowVersion: string;
  allowedActions: AssetActionName[];
  statusTargets: AssetStatus[];
}

export interface AssigneeItem {
  userName: string;
  displayName: string;
}

export interface LinkedAsset {
  assetTag: string;
  name: string;
}

export function linkedAssets(json: string | null | undefined): LinkedAsset[] {
  if (!json) return [];
  try {
    const v = JSON.parse(json) as unknown;
    return Array.isArray(v) ? (v as LinkedAsset[]) : [];
  } catch {
    return [];
  }
}

export interface MovementItem {
  movementId: number;
  movementType: string;
  effectiveDate: string;
  fromStatus?: string | null;
  toStatus: string;
  fromLocationName?: string | null;
  toLocationName?: string | null;
  fromDepartmentName?: string | null;
  toDepartmentName?: string | null;
  fromUserName?: string | null;
  toUserName?: string | null;
  remarks?: string | null;
  createdByName?: string | null;
  createdAt: string;
}

export type AssetStatus = 'InStore' | 'Allocated' | 'InRepair' | 'Retired' | 'Lost' | 'Disposed';
export type AssetActionName = 'Allocate' | 'Return' | 'Transfer' | 'StatusChange' | 'Dispose';

export const STATUSES: { code: AssetStatus; label: string }[] = [
  { code: 'InStore', label: 'In store' },
  { code: 'Allocated', label: 'Allocated' },
  { code: 'InRepair', label: 'In repair' },
  { code: 'Retired', label: 'Retired' },
  { code: 'Lost', label: 'Lost' },
  { code: 'Disposed', label: 'Disposed' },
];
export const statusLabel = (s: string) => STATUSES.find((x) => x.code === s)?.label ?? s;
export const CLASSIFICATIONS = ['Fixed', 'IT', 'Furniture', 'Vehicle', 'Machinery', 'Consumable', 'Other'];
export const CONDITIONS = ['New', 'Good', 'Fair', 'Poor', 'Damaged'];
export const DISPOSAL_METHODS = [
  { code: 'Sold', label: 'Sold' },
  { code: 'Scrapped', label: 'Scrapped' },
  { code: 'Donated', label: 'Donated' },
  { code: 'WrittenOff', label: 'Written off' },
  { code: 'Returned', label: 'Returned to vendor' },
];

/** Date part (yyyy-MM-dd) of an API date, or empty. */
export const dateOnly = (v: string | null | undefined) => (v ? v.slice(0, 10) : '');

export function money(v: number | null | undefined, currency?: string | null): string {
  if (v === null || v === undefined) return '';
  try {
    return new Intl.NumberFormat(undefined, { style: currency ? 'currency' : 'decimal', currency: currency ?? undefined, maximumFractionDigits: 2 }).format(v);
  } catch {
    return v.toFixed(2);
  }
}

/** The lifecycle colour with the organisation's own status name when there is one. */
export function StatusChip({ status, name }: { status: string; name?: string | null }) {
  return <span className={`chip status-${status}`}>{name ?? statusLabel(status)}</span>;
}
