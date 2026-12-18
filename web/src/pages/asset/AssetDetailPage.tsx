import { useEffect, useMemo, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useNavigate, useParams } from 'react-router';
import { api, blobUrl, upload } from '../../api/client';
import { DISPOSAL_METHODS, StatusChip, dateOnly, linkedAssets, money, statusLabel, type AssetActionName, type AssetDetails, type MovementItem } from '../../api/asset';
import { localTime } from '../../api/platform';
import type { FormVersionDefinition } from '../../api/types';
import { useAuth } from '../../auth/AuthContext';
import { MasterSelect, SearchSelect } from '../../components/SearchSelect';
import { DepartmentUserSelect, UsersMultiSelect } from '../../components/DepartmentUserSelect';
import { DocumentsPanel } from '../../components/Documents';
import { HistoryPanel } from '../../components/History';
import { Tabs } from '../../components/Tabs';
import { Dialog, ErrorAlert } from '../../components/ui';
import { displayValue, isVisible } from '../../forms/definition';
import { useLookups } from '../../forms/useLookups';
import { MASTER_LISTS, useDataLabel } from '../../forms/masters';
import { useConditions, useLookupList } from '../../forms/masters';
import { useT } from '../../i18n';

const MAX_FILE = 20 * 1024 * 1024;
import { AssetLabelDialog } from './AssetLabel';
import { AssetMaintenance } from '../maintenance/AssetMaintenance';
import { AssetAudits } from '../audit/AssetAudits';

type DetailTab = 'overview' | 'movements' | 'maintenance' | 'audits' | 'files' | 'changes';

const ACTIONS: { id: AssetActionName; label: string; route: string; permission: string }[] = [
  { id: 'Allocate', label: 'Allocate', route: 'allocate', permission: 'Asset.Assets.Move' },
  { id: 'Transfer', label: 'Transfer', route: 'transfer', permission: 'Asset.Assets.Move' },
  { id: 'Return', label: 'Return to store', route: 'return', permission: 'Asset.Assets.Move' },
  { id: 'StatusChange', label: 'Change status', route: 'status', permission: 'Asset.Assets.Move' },
  { id: 'Dispose', label: 'Dispose', route: 'dispose', permission: 'Asset.Assets.Dispose' },
];

export function AssetDetailPage() {
  const { tag = '' } = useParams();
  const { can, user } = useAuth();
  const navigate = useNavigate();
  const [tab, setTab] = useState<DetailTab>('overview');
  const canAudit = ['Audit.Campaigns.Read', 'Audit.Campaigns.Manage', 'Audit.Campaigns.Conduct', 'Audit.Campaigns.Approve'].some(can);
  const [label, setLabel] = useState(false);
  const dataLabel = useDataLabel();
  const [action, setAction] = useState<AssetActionName | null>(null);
  const asset = useQuery({ queryKey: ['asset', tag], queryFn: () => api.get<AssetDetails>(`/asset/assets/${encodeURIComponent(tag)}`) });
  const a = asset.data;

  if (asset.isLoading) return <div className="empty">Loading asset…</div>;
  if (!a) return <><ErrorAlert error={asset.error} /><p><Link to="/assets">Back to the asset register</Link></p></>;

  const actions = ACTIONS.filter((x) => a.allowedActions.includes(x.id) && can(x.permission));
  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs"><Link to="/assets">Asset register</Link></p>
          <div className="title-row">
            <h1 className="page-title">{a.name}</h1>
            <StatusChip status={a.status} name={a.statusName && dataLabel(MASTER_LISTS.statuses, a.statusCode, a.statusName)} />
          </div>
          <p className="sub"><span className="num">{a.assetTag}</span> · {dataLabel(MASTER_LISTS.categories, a.categoryCode, a.categoryName)}{a.brandName && <> · {a.brandName}{a.modelName && <> {a.modelName}</>}</>}{a.serialNumber && <> · SN {a.serialNumber}</>}</p>
        </div>
        <div className="actions">
          <button type="button" className="btn" onClick={() => setLabel(true)}>Label</button>
          {can('Asset.Assets.Manage') && a.status !== 'Disposed' && <button type="button" className="btn" onClick={() => navigate(`/assets/${encodeURIComponent(a.assetTag)}/edit`)}>Edit</button>}
          {actions.map((x) => (
            <button key={x.id} type="button" className={x.id === 'Dispose' ? 'btn danger' : x.id === actions[0]?.id ? 'btn primary' : 'btn'} onClick={() => setAction(x.id)}>{x.label}</button>
          ))}
        </div>
      </div>

      <Tabs tabs={[{ id: 'overview', label: 'Overview' }, { id: 'movements', label: 'Movements' }, { id: 'maintenance', label: 'Maintenance and tickets' }, ...(canAudit ? [{ id: 'audits' as DetailTab, label: 'Audits' }] : []), { id: 'files', label: 'Files' }, { id: 'changes', label: 'Change history' }]} value={tab} onChange={setTab} label="Asset sections" />
      {tab === 'overview' && <Overview a={a} />}
      {tab === 'movements' && <Movements tag={a.assetTag} />}
      {tab === 'audits' && <AssetAudits tag={a.assetTag} />}
      {tab === 'maintenance' && <AssetMaintenance tag={a.assetTag} editable={a.status !== 'Disposed'} />}
      {tab === 'files' && <div className="panel"><DocumentsPanel basePath={`/asset/assets/${encodeURIComponent(a.assetTag)}`} canManage={can('Asset.Assets.Manage') && a.status !== 'Disposed'} /></div>}
      {tab === 'changes' && <div className="panel"><HistoryPanel module="Asset" entityType="Asset" entityId={a.assetTag} /></div>}

      {label && <AssetLabelDialog asset={a} tenantName={user?.tenantName ?? ''} onClose={() => setLabel(false)} />}
      {action && <MoveDialog asset={a} action={action} onClose={() => setAction(null)} onDone={(saved) => { setAction(null); if (saved.assetTag !== tag) navigate(`/assets/${saved.assetTag}`); }} />}
    </>
  );
}

function Row({ label, children }: { label: string; children: React.ReactNode }) {
  if (children === null || children === undefined || children === '') return null;
  return <><dt>{label}</dt><dd>{children}</dd></>;
}

function Overview({ a }: { a: AssetDetails }) {
  const { label: conditionLabel } = useConditions();
  const dataLabel = useDataLabel();
  const expiry = a.warrantyExpiry ? new Date(a.warrantyExpiry) : null;
  const daysLeft = expiry ? Math.ceil((expiry.getTime() - Date.now()) / 86_400_000) : null;
  const children = linkedAssets(a.linkedAssetsJson);
  const range = (from?: string | null, to?: string | null) => (from || to ? `${dateOnly(from) || '…'} to ${dateOnly(to) || '…'}` : null);
  const pct = (v?: number | null) => (v === null || v === undefined ? null : `${v}%`);
  return (
    <div className="detail-grid">
      <section className="panel">
        <h2 className="panel-title">Asset details</h2>
        <div className="asset-ov">
          <AssetPhoto a={a} />
          <dl className="kv">
            <Row label="Category">{dataLabel(MASTER_LISTS.categories, a.categoryCode, a.categoryName)}</Row>
            <Row label="Status">{a.statusName ? dataLabel(MASTER_LISTS.statuses, a.statusCode, a.statusName) : statusLabel(a.status)}</Row>
            <Row label="Location">{a.locationName ? <>{a.locationName} <span className="help">{a.locationCode}</span></> : 'Not set'}</Row>
            <Row label="Geo location">{a.latitude != null && a.longitude != null ? <a href={`https://www.openstreetmap.org/?mlat=${a.latitude}&mlon=${a.longitude}#map=17/${a.latitude}/${a.longitude}`} target="_blank" rel="noreferrer">{a.latitude}, {a.longitude}</a> : null}</Row>
            <Row label="Registered">{localTime(a.createdAt)}</Row>
            {a.status === 'Disposed' && <Row label="Disposed">{dateOnly(a.disposedAt)} · {DISPOSAL_METHODS.find((m) => m.code === a.disposalMethod)?.label ?? a.disposalMethod}{a.disposalValue != null && <> · {money(a.disposalValue, a.currencyCode)}</>}</Row>}
          </dl>
        </div>
      </section>
      <section className="panel">
        <h2 className="panel-title">Additional information</h2>
        <dl className="kv">
          <Row label="Condition">{conditionLabel(a.condition)}</Row>
          <Row label="Brand">{a.brandName ?? a.manufacturer}</Row>
          <Row label="Model">{a.modelName ?? a.model}</Row>
          <Row label="Serial no">{a.serialNumber}</Row>
          <Row label="Part of">{a.parentAssetTag ? <Link to={`/assets/${encodeURIComponent(a.parentAssetTag)}`}>{a.parentAssetTag} · {a.parentAssetName}</Link> : null}</Row>
          <Row label="Linked assets">{children.length ? <>{children.map((c, i) => <span key={c.assetTag}>{i > 0 && ', '}<Link to={`/assets/${encodeURIComponent(c.assetTag)}`}>{c.assetTag}</Link> {c.name}</span>)}</> : null}</Row>
          <Row label="Description">{a.description}</Row>
        </dl>
      </section>
      <section className="panel">
        <h2 className="panel-title">Purchase information</h2>
        {!(a.vendorName || a.purchaseDate || a.purchaseCost != null || a.invoiceNumber || a.purchaseOrderNo || a.invoiceDate) && <p className="help">Nothing recorded yet. Use Edit to add the vendor and invoice.</p>}
        <dl className="kv">
          <Row label="Vendor">{a.vendorName}</Row>
          <Row label="PO number">{a.purchaseOrderNo}</Row>
          <Row label="Invoice no">{a.invoiceNumber}</Row>
          <Row label="Invoice date">{dateOnly(a.invoiceDate)}</Row>
          <Row label="Purchase date">{dateOnly(a.purchaseDate)}</Row>
          <Row label="Purchase price">{money(a.purchaseCost, a.currencyCode)}</Row>
        </dl>
      </section>
      <section className="panel">
        <h2 className="panel-title">Financial information</h2>
        {!(a.capitalizationPrice != null || a.capitalizationDate || a.endOfLife || a.depreciationPercent != null || a.accumulatedDepreciation != null || a.scrapValue != null || a.incomeTaxDepreciationPercent != null) && <p className="help">Nothing recorded yet.</p>}
        <dl className="kv">
          <Row label="Capitalization price">{money(a.capitalizationPrice, a.currencyCode)}</Row>
          <Row label="Capitalization date">{dateOnly(a.capitalizationDate)}</Row>
          <Row label="End of life">{dateOnly(a.endOfLife)}</Row>
          <Row label="Depreciation">{pct(a.depreciationPercent)}</Row>
          <Row label="Accumulated depreciation">{money(a.accumulatedDepreciation, a.currencyCode)}</Row>
          <Row label="Scrap value">{money(a.scrapValue, a.currencyCode)}</Row>
          <Row label="Income tax depreciation">{pct(a.incomeTaxDepreciationPercent)}</Row>
        </dl>
      </section>
      <section className="panel">
        <h2 className="panel-title">Allotment</h2>
        <dl className="kv">
          <Row label="Department">{a.departmentName ? dataLabel(MASTER_LISTS.departments, a.departmentCode, a.departmentName) : 'Not set'}</Row>
          <Row label="Transferred to">{a.assignedUserDisplayName ? <>{a.assignedUserDisplayName} <span className="help">({a.assignedUserName}) since {dateOnly(a.assignedAt)}</span></> : 'Nobody'}</Row>
          <Row label="Remarks">{a.remarks}</Row>
        </dl>
      </section>
      <section className="panel">
        <h2 className="panel-title">Warranty &amp; AMC</h2>
        {!(a.warrantyStart || a.warrantyExpiry || a.warrantyVendorName || a.amcVendorName || a.amcStart || a.amcEnd || a.insuranceStart || a.insuranceEnd) && <p className="help">Nothing recorded yet.</p>}
        <dl className="kv">
          <Row label="Warranty vendor">{a.warrantyVendorName}</Row>
          <Row label="Warranty">{a.warrantyStart || a.warrantyExpiry ? <>{range(a.warrantyStart, a.warrantyExpiry)}{daysLeft !== null && <span className={daysLeft < 0 ? 'help' : daysLeft <= 30 ? 'warn-text' : 'help'}> ({daysLeft < 0 ? 'expired' : `${daysLeft} days left`})</span>}</> : null}</Row>
          <Row label="AMC vendor">{a.amcVendorName}</Row>
          <Row label="AMC">{range(a.amcStart, a.amcEnd)}</Row>
          <Row label="Insurance">{range(a.insuranceStart, a.insuranceEnd)}</Row>
          <Row label="Warranty notes">{a.warrantyNotes}</Row>
        </dl>
      </section>
      <CustomFields a={a} />
    </div>
  );
}

function AssetPhoto({ a }: { a: AssetDetails }) {
  const [url, setUrl] = useState<string | null>(null);
  const docId = a.imageDocumentId;
  useEffect(() => {
    if (!docId) { setUrl(null); return undefined; }
    let made: string | null = null;
    let live = true;
    blobUrl(`/asset/assets/${encodeURIComponent(a.assetTag)}/documents/${docId}`).then((u) => { made = u; if (live) setUrl(u); else URL.revokeObjectURL(u); }).catch(() => undefined);
    return () => { live = false; if (made) URL.revokeObjectURL(made); };
  }, [docId, a.assetTag]);
  if (!url) return null;
  return <img className="asset-photo" src={url} alt={a.name} />;
}

function CustomFields({ a }: { a: AssetDetails }) {
  const form = useQuery({ queryKey: ['definition', a.formCode], queryFn: () => api.get<FormVersionDefinition>(`/forms/${a.formCode}/definition`), enabled: !!a.formCode, retry: false });
  let data: Record<string, unknown> = {};
  try {
    data = a.extraJson ? (JSON.parse(a.extraJson) as Record<string, unknown>) : {};
  } catch {
    data = {};
  }
  const lookups = useLookups(form.data?.definition, [data]);
  const def = form.data?.definition;
  const fields = def ? def.fields.filter((f) => isVisible(f, data) && data[f.code] !== undefined) : Object.keys(data).map((k) => ({ code: k, label: k }));
  if (!fields.length) return null;
  return (
    <section className="panel">
      <h2 className="panel-title">{a.typeName ? `${a.typeName} details` : 'Custom fields'}</h2>
      <dl className="kv">
        {fields.map((f) => {
          const field = def?.fields.find((x) => x.code === f.code);
          const labels = field?.lookupList ? lookups.get(field.lookupList) : undefined;
          return <Row key={f.code} label={f.label}>{displayValue(field, data[f.code], labels)}</Row>;
        })}
      </dl>
    </section>
  );
}

function Movements({ tag }: { tag: string }) {
  const history = useQuery({ queryKey: ['asset-history', tag], queryFn: () => api.get<MovementItem[]>(`/asset/assets/${encodeURIComponent(tag)}/history`) });
  const change = (from?: string | null, to?: string | null) => (from === to || (!from && !to) ? null : `${from ?? 'none'} → ${to ?? 'none'}`);
  return (
    <div className="panel">
      <ErrorAlert error={history.error} />
      <ol className="timeline">
        {history.data?.map((m) => (
          <li key={m.movementId}>
            <div><strong>{movementLabel(m.movementType)}</strong> <span className="help">{dateOnly(m.effectiveDate)} · by {m.createdByName ?? 'system'} · {localTime(m.createdAt)}</span></div>
            <ul className="help">
              {change(m.fromStatus ? statusLabel(m.fromStatus) : null, statusLabel(m.toStatus)) && <li>Status: {change(m.fromStatus ? statusLabel(m.fromStatus) : null, statusLabel(m.toStatus))}</li>}
              {change(m.fromUserName, m.toUserName) && <li>Person: {change(m.fromUserName, m.toUserName)}</li>}
              {change(m.fromLocationName, m.toLocationName) && <li>Location: {change(m.fromLocationName, m.toLocationName)}</li>}
              {change(m.fromDepartmentName, m.toDepartmentName) && <li>Department: {change(m.fromDepartmentName, m.toDepartmentName)}</li>}
              {m.statusName && <li>Transfer status: {m.statusName}</li>}
              {m.vendorName && <li>Vendor: {m.vendorName}</li>}
              {m.ccNames && <li>Person CC: {m.ccNames}</li>}
              {m.remarks && <li>Remarks: {m.remarks}</li>}
            </ul>
          </li>
        ))}
      </ol>
      {history.data?.length === 0 && <p className="help">No movements yet.</p>}
    </div>
  );
}

const movementLabel = (t: string) => ({ Register: 'Registered', Allocate: 'Allocated', Return: 'Returned to store', Transfer: 'Transferred', StatusChange: 'Status changed', Dispose: 'Disposed', Update: 'Updated' })[t] ?? t;

function MoveDialog({ asset, action, onClose, onDone }: { asset: AssetDetails; action: AssetActionName; onClose: () => void; onDone: (a: AssetDetails) => void }) {
  const queryClient = useQueryClient();
  const meta = ACTIONS.find((x) => x.id === action)!;
  const [userName, setUserName] = useState('');
  const [locationCode, setLocationCode] = useState('');
  const [departmentCode, setDepartmentCode] = useState('');
  const [status, setStatus] = useState(asset.statusTargets[0] ?? '');
  const [condition, setCondition] = useState('');
  const conditions = useConditions();
  const [effectiveDate, setEffectiveDate] = useState(new Date().toISOString().slice(0, 10));
  const [remarks, setRemarks] = useState('');
  const [disposalMethod, setDisposalMethod] = useState('');
  const [disposalValue, setDisposalValue] = useState('');
  const [confirmDispose, setConfirmDispose] = useState(false);
  const t = useT();
  const { can } = useAuth();

  // Allocate and Transfer: the status the asset moves to, from the Status master, limited to the statuses that fit
  // where the asset ends up (with a person: an allotted status; in store: an unallotted one).
  const moving = action === 'Allocate' || action === 'Transfer';
  const statusType = action === 'Allocate' || asset.status === 'Allocated' ? 'Allotted' : 'Unallotted';
  const statuses = useLookupList(MASTER_LISTS.statuses);
  const statusItems = useMemo(() => (statuses.data ?? []).filter((s) => s.isActive && s.hint?.startsWith(statusType)), [statuses.data, statusType]);
  const [transferStatus, setTransferStatus] = useState('');
  useEffect(() => {
    if (!moving || transferStatus || !statusItems.length) return;
    setTransferStatus(statusItems.find((s) => s.code === asset.statusCode)?.code ?? statusItems[0]!.code);
  }, [moving, transferStatus, statusItems, asset.statusCode]);
  const [vendorCode, setVendorCode] = useState('');
  const [ccUsers, setCcUsers] = useState<string[]>([]);
  const [files, setFiles] = useState<File[]>([]);
  const [tooBig, setTooBig] = useState<string | null>(null);
  const canAttach = moving && can('Asset.Assets.Manage');

  const move = useMutation({
    mutationFn: async () => {
      const saved = await api.post<AssetDetails>(`/asset/assets/${encodeURIComponent(asset.assetTag)}/${meta.route}`, {
        userName: userName.trim() || null,
        locationCode: locationCode.trim() || null,
        departmentCode: departmentCode.trim() || null,
        status: action === 'StatusChange' ? status : null,
        condition: condition || null,
        effectiveDate,
        remarks: remarks.trim() || null,
        disposalMethod: action === 'Dispose' ? disposalMethod : null,
        disposalValue: action === 'Dispose' && disposalValue.trim() !== '' ? Number(disposalValue) : null,
        rowVersion: asset.rowVersion,
        statusCode: moving ? transferStatus || null : null,
        vendorCode: moving ? vendorCode || null : null,
        ccUserNames: moving && ccUsers.length ? ccUsers : null,
      });
      // The move is saved; the files go to the asset (Files tab).
      if (canAttach) for (const file of files) await upload(`/asset/assets/${encodeURIComponent(saved.assetTag)}/documents`, file, { category: 'Document' });
      return saved;
    },
    onSuccess: async (saved) => {
      await queryClient.invalidateQueries({ queryKey: ['documents', `/asset/assets/${encodeURIComponent(saved.assetTag)}`] });
      queryClient.setQueryData(['asset', saved.assetTag], saved);
      await queryClient.invalidateQueries({ queryKey: ['assets'] });
      await queryClient.invalidateQueries({ queryKey: ['asset-history', saved.assetTag] });
      onDone(saved);
    },
  });

  const ready =
    action === 'Allocate' ? !!(userName.trim() || locationCode.trim() || departmentCode.trim())
    : action === 'Transfer' ? !!(userName.trim() || locationCode.trim() || departmentCode.trim() || (transferStatus && transferStatus !== asset.statusCode))
    : action === 'StatusChange' ? !!status
    : action === 'Dispose' ? !!disposalMethod && confirmDispose
    : true;
  const complete = ready && (!moving || !!transferStatus);

  const titles: Record<AssetActionName, string> = {
    Allocate: `Allocate ${asset.assetTag}`,
    Transfer: `Transfer ${asset.assetTag}`,
    Return: `Return ${asset.assetTag} to store`,
    StatusChange: `Change status of ${asset.assetTag}`,
    Dispose: `Dispose of ${asset.assetTag}`,
  };

  return (
    <Dialog
      title={titles[action]}
      onClose={onClose}
      footer={<><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className={action === 'Dispose' ? 'btn danger' : 'btn primary'} disabled={!complete || move.isPending} onClick={() => move.mutate()}>{move.isPending ? 'Saving…' : meta.label}</button></>}
    >
      <ErrorAlert error={move.error} />
      {action === 'Allocate' && <p className="help">Give the asset to a person. You can also set where it will be used.</p>}
      {action === 'Transfer' && <p className="help">Change only what moves. Currently with {asset.assignedUserDisplayName ?? 'nobody'} at {asset.locationName ?? 'no location'}.</p>}
      {action === 'Return' && <p className="help">The asset goes back into store and is no longer with {asset.assignedUserDisplayName ?? 'anyone'}.</p>}
      {moving && <DepartmentUserSelect label={t('asset.move.person', 'Person')} atMyLocation value={userName} onChange={setUserName} emptyLabel={t('asset.move.nobody', 'Nobody')} placeholder={t('asset.move.personPlaceholder', 'Choose a user')} />}
      {(action === 'Allocate' || action === 'Transfer' || action === 'Return') && (
        <div className="row2">
          <MasterSelect canAdd master="locations" label={action === 'Return' ? t('asset.move.storeLocation', 'Store location') : t('asset.move.location', 'Location')} value={locationCode} onChange={setLocationCode} />
          {action !== 'Return' && <MasterSelect canAdd master="departments" label={t('asset.move.department', 'Department')} value={departmentCode} onChange={setDepartmentCode} />}
        </div>
      )}
      {moving && (
        <div className="row2">
          <div className="field">
            <span className="label">{t('asset.move.transferStatus', 'Transfer status')}<span className="req">*</span></span>
            <SearchSelect items={statusItems} loading={statuses.isLoading} value={transferStatus} onChange={setTransferStatus} placeholder={t('asset.move.chooseStatus', 'Choose a status')} invalid={!statuses.isLoading && !transferStatus} />
          </div>
          <MasterSelect canAdd master="vendors" label={t('asset.move.vendor', 'Vendor')} value={vendorCode} onChange={setVendorCode} />
        </div>
      )}
      {action === 'StatusChange' && (
        <label className="field">
          <span className="label">New status<span className="req">*</span></span>
          <select className="select" value={status} onChange={(e) => setStatus(e.target.value as typeof status)}>
            {asset.statusTargets.map((s) => <option key={s} value={s}>{statusLabel(s)}</option>)}
          </select>
        </label>
      )}
      {action === 'Dispose' && (
        <div className="row2">
          <label className="field">
            <span className="label">How<span className="req">*</span></span>
            <select className="select" value={disposalMethod} onChange={(e) => setDisposalMethod(e.target.value)}>
              <option value="">Choose</option>
              {DISPOSAL_METHODS.map((m) => <option key={m.code} value={m.code}>{m.label}</option>)}
            </select>
          </label>
          <label className="field"><span className="label">Value received</span><input className="input" type="number" min={0} value={disposalValue} onChange={(e) => setDisposalValue(e.target.value)} /></label>
        </div>
      )}
      <div className="row2">
        {action !== 'Dispose' && (
          <MasterSelect master="conditions" label={t('asset.move.condition', 'Condition')} value={condition} onChange={setCondition}
            emptyLabel={t('asset.move.conditionUnchanged', 'Unchanged ({{condition}})', { condition: conditions.label(asset.condition) || t('asset.move.notSet', 'not set') })} />
        )}
        <label className="field"><span className="label">{t('asset.move.effectiveDate', 'Effective date')}</span><input className="input" type="date" value={effectiveDate} max={new Date().toISOString().slice(0, 10)} onChange={(e) => setEffectiveDate(e.target.value)} /></label>
      </div>
      {moving && (
        <UsersMultiSelect label={t('asset.move.personCc', 'Person CC')} value={ccUsers} onChange={setCcUsers} placeholder={t('asset.move.ccPlaceholder', 'Select one or more people')}
          help={t('asset.move.ccHelp', 'When the asset is transferred, an email goes to the people in CC.')} />
      )}
      {canAttach && (
        <div className="field">
          <span className="label">{t('asset.move.files', 'Upload files')}</span>
          <div className="move-files">
            <label className="btn">
              {t('asset.move.attach', 'Attach files')}
              <input type="file" multiple hidden onChange={(e) => {
                const picked = [...(e.target.files ?? [])];
                e.target.value = '';
                const big = picked.find((f) => f.size > MAX_FILE);
                setTooBig(big ? t('asset.move.fileTooBig', '{{name}} is larger than 20 MB.', { name: big.name }) : null);
                setFiles([...files, ...picked.filter((f) => f.size <= MAX_FILE)]);
              }} />
            </label>
            <span className="help">{t('asset.move.filesHelp', 'Added to the asset, under Files.')}</span>
          </div>
          {tooBig && <span className="error-text">{tooBig}</span>}
          {files.length > 0 && (
            <ul className="af-filelist">
              {files.map((file, i) => (
                <li key={`${file.name}-${i}`}>{file.name} <span className="help">({Math.ceil(file.size / 1024)} KB)</span> <button type="button" className="link" onClick={() => setFiles(files.filter((_, j) => j !== i))}>{t('common.remove', 'Remove')}</button></li>
              ))}
            </ul>
          )}
        </div>
      )}
      <label className="field"><span className="label">{t('asset.move.remarks', 'Remarks')}</span><textarea className="textarea" value={remarks} maxLength={500} onChange={(e) => setRemarks(e.target.value)} /></label>
      {action === 'Dispose' && <label className="check"><input type="checkbox" checked={confirmDispose} onChange={(e) => setConfirmDispose(e.target.checked)} /> I understand a disposed asset cannot be changed again.</label>}
    </Dialog>
  );
}
