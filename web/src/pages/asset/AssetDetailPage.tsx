import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useNavigate, useParams } from 'react-router';
import { api } from '../../api/client';
import { CONDITIONS, DISPOSAL_METHODS, StatusChip, dateOnly, money, statusLabel, type AssetActionName, type AssetDetails, type MovementItem } from '../../api/asset';
import { localTime } from '../../api/platform';
import type { FormVersionDefinition } from '../../api/types';
import { useAuth } from '../../auth/AuthContext';
import { MasterSelect } from '../../components/SearchSelect';
import { DocumentsPanel } from '../../components/Documents';
import { HistoryPanel } from '../../components/History';
import { Tabs } from '../../components/Tabs';
import { UserPicker } from '../../components/UserPicker';
import { Dialog, ErrorAlert } from '../../components/ui';
import { displayValue, isVisible } from '../../forms/definition';
import { useLookups } from '../../forms/useLookups';
import { AssetForm } from './AssetForm';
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
  const [editing, setEditing] = useState(false);
  const [label, setLabel] = useState(false);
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
            <StatusChip status={a.status} />
          </div>
          <p className="sub"><span className="num">{a.assetTag}</span> · {a.typeName} · {a.categoryName}{a.serialNumber && <> · SN {a.serialNumber}</>}</p>
        </div>
        <div className="actions">
          <button type="button" className="btn" onClick={() => setLabel(true)}>Label</button>
          {can('Asset.Assets.Manage') && a.status !== 'Disposed' && <button type="button" className="btn" onClick={() => setEditing(true)}>Edit</button>}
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

      {editing && <AssetForm asset={a} onClose={() => setEditing(false)} onSaved={() => setEditing(false)} />}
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
  const expiry = a.warrantyExpiry ? new Date(a.warrantyExpiry) : null;
  const daysLeft = expiry ? Math.ceil((expiry.getTime() - Date.now()) / 86_400_000) : null;
  return (
    <div className="detail-grid">
      <section className="panel">
        <h2 className="panel-title">Where it is</h2>
        <dl className="kv">
          <Row label="Status">{statusLabel(a.status)}</Row>
          <Row label="Condition">{a.condition}</Row>
          <Row label="With">{a.assignedUserDisplayName ? <>{a.assignedUserDisplayName} <span className="help">({a.assignedUserName}) since {dateOnly(a.assignedAt)}</span></> : 'Nobody'}</Row>
          <Row label="Location">{a.locationName ? <>{a.locationName} <span className="help">{a.locationCode}</span></> : 'Not set'}</Row>
          <Row label="Department">{a.departmentName ?? 'Not set'}</Row>
          {a.status === 'Disposed' && <Row label="Disposed">{dateOnly(a.disposedAt)} · {DISPOSAL_METHODS.find((m) => m.code === a.disposalMethod)?.label ?? a.disposalMethod}{a.disposalValue != null && <> · {money(a.disposalValue, a.currencyCode)}</>}</Row>}
        </dl>
      </section>
      <section className="panel">
        <h2 className="panel-title">Details</h2>
        <dl className="kv">
          <Row label="Classification">{a.classification}</Row>
          <Row label="Manufacturer">{a.manufacturer}</Row>
          <Row label="Model">{a.model}</Row>
          <Row label="Serial number">{a.serialNumber}</Row>
          <Row label="Description">{a.description}</Row>
          <Row label="Registered">{localTime(a.createdAt)}</Row>
        </dl>
      </section>
      <section className="panel">
        <h2 className="panel-title">Purchase and warranty</h2>
        {!(a.vendorName || a.purchaseDate || a.purchaseCost != null || a.invoiceNumber || a.purchaseOrderNo || a.warrantyStart || a.warrantyExpiry || a.warrantyNotes) && <p className="help">Nothing recorded yet. Use Edit to add the vendor, invoice and warranty.</p>}
        <dl className="kv">
          <Row label="Vendor">{a.vendorName}</Row>
          <Row label="Purchase date">{dateOnly(a.purchaseDate)}</Row>
          <Row label="Cost">{money(a.purchaseCost, a.currencyCode)}</Row>
          <Row label="Invoice">{a.invoiceNumber}</Row>
          <Row label="Purchase order">{a.purchaseOrderNo}</Row>
          <Row label="Warranty">{a.warrantyStart || a.warrantyExpiry ? <>{dateOnly(a.warrantyStart) || '…'} to {dateOnly(a.warrantyExpiry) || '…'}{daysLeft !== null && <span className={daysLeft < 0 ? 'help' : daysLeft <= 30 ? 'warn-text' : 'help'}> ({daysLeft < 0 ? 'expired' : `${daysLeft} days left`})</span>}</> : null}</Row>
          <Row label="Warranty notes">{a.warrantyNotes}</Row>
        </dl>
      </section>
      <CustomFields a={a} />
    </div>
  );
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
      <h2 className="panel-title">{a.typeName} details</h2>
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
  const [effectiveDate, setEffectiveDate] = useState(new Date().toISOString().slice(0, 10));
  const [remarks, setRemarks] = useState('');
  const [disposalMethod, setDisposalMethod] = useState('');
  const [disposalValue, setDisposalValue] = useState('');
  const [confirmDispose, setConfirmDispose] = useState(false);

  const move = useMutation({
    mutationFn: () =>
      api.post<AssetDetails>(`/asset/assets/${encodeURIComponent(asset.assetTag)}/${meta.route}`, {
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
      }),
    onSuccess: async (saved) => {
      queryClient.setQueryData(['asset', saved.assetTag], saved);
      await queryClient.invalidateQueries({ queryKey: ['assets'] });
      await queryClient.invalidateQueries({ queryKey: ['asset-history', saved.assetTag] });
      onDone(saved);
    },
  });

  const ready =
    action === 'Allocate' ? !!(userName.trim() || locationCode.trim() || departmentCode.trim())
    : action === 'Transfer' ? !!(userName.trim() || locationCode.trim() || departmentCode.trim())
    : action === 'StatusChange' ? !!status
    : action === 'Dispose' ? !!disposalMethod && confirmDispose
    : true;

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
      footer={<><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className={action === 'Dispose' ? 'btn danger' : 'btn primary'} disabled={!ready || move.isPending} onClick={() => move.mutate()}>{move.isPending ? 'Saving…' : meta.label}</button></>}
    >
      <ErrorAlert error={move.error} />
      {action === 'Allocate' && <p className="help">Give the asset to a person. You can also set where it will be used.</p>}
      {action === 'Transfer' && <p className="help">Change only what moves. Currently with {asset.assignedUserDisplayName ?? 'nobody'} at {asset.locationName ?? 'no location'}.</p>}
      {action === 'Return' && <p className="help">The asset goes back into store and is no longer with {asset.assignedUserDisplayName ?? 'anyone'}.</p>}
      {(action === 'Allocate' || action === 'Transfer') && <UserPicker label="Person" value={userName} onChange={setUserName}  />}
      {(action === 'Allocate' || action === 'Transfer' || action === 'Return') && (
        <div className="row2">
          <MasterSelect master="locations" label={action === 'Return' ? 'Store location' : 'Location'} value={locationCode} onChange={setLocationCode} />
          {action !== 'Return' && <MasterSelect master="departments" label="Department" value={departmentCode} onChange={setDepartmentCode} />}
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
      {action !== 'Dispose' && (
        <label className="field">
          <span className="label">Condition</span>
          <select className="select" value={condition} onChange={(e) => setCondition(e.target.value)}>
            <option value="">Unchanged ({asset.condition})</option>
            {CONDITIONS.map((c) => <option key={c}>{c}</option>)}
          </select>
        </label>
      )}
      <div className="row2">
        <label className="field"><span className="label">Effective date</span><input className="input" type="date" value={effectiveDate} max={new Date().toISOString().slice(0, 10)} onChange={(e) => setEffectiveDate(e.target.value)} /></label>
      </div>
      <label className="field"><span className="label">Remarks</span><textarea className="textarea" value={remarks} maxLength={500} onChange={(e) => setRemarks(e.target.value)} /></label>
      {action === 'Dispose' && <label className="check"><input type="checkbox" checked={confirmDispose} onChange={(e) => setConfirmDispose(e.target.checked)} /> I understand a disposed asset cannot be changed again.</label>}
    </Dialog>
  );
}
