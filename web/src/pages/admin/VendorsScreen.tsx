import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api/client';
import { VENDOR_RATINGS, type VendorItem } from '../../api/asset';
import { qs } from '../../api/platform';
import type { PagedList } from '../../api/types';
import { useAuth } from '../../auth/AuthContext';
import { HistoryPanel } from '../../components/History';
import { ChangedCell, MasterHistory, MasterToolbar, SortTh, sortRows, type MasterView, type SortState } from '../../components/MasterParts';
import { PrintLabelsDialog } from '../../labels/LazyPrint';
import { vendorRows } from '../../labels/rows';
import { MasterSelect } from '../../components/SearchSelect';
import { Tabs, TabSteps, type TabItem } from '../../components/Tabs';
import { Dialog, ErrorAlert } from '../../components/ui';
import { ActiveChip, CODE, CodeField } from './CategoriesScreen';

export const VENDOR_MANAGE = 'Asset.Masters.Manage';
const MANAGE = VENDOR_MANAGE;
const money = new Intl.NumberFormat('en-IN', { style: 'currency', currency: 'INR', maximumFractionDigits: 2 });

/** Search across the columns people look vendors up by. */
function matches(v: VendorItem, term: string): boolean {
  const t = term.trim().toLocaleLowerCase();
  if (!t) return true;
  return [v.code, v.name, v.contactName, v.email, v.phone, v.taxNumber, v.city].some((x) => !!x && x.toLocaleLowerCase().includes(t));
}

/** The vendor master (Core.Vendor), shown under Application Master. Vendors are flat: no parent/child. */
export function VendorsScreen() {
  const { can, user } = useAuth();
  const [printing, setPrinting] = useState(false);
  const canManage = can(MANAGE);
  const [view, setView] = useState<MasterView>('table');
  const [search, setSearch] = useState('');
  const [inactive, setInactive] = useState(false);
  const [sort, setSort] = useState<SortState>(null);
  const [open, setOpen] = useState<VendorItem | 'new' | null>(null);
  const list = useQuery({
    queryKey: ['asset-vendors', 'all', inactive],
    queryFn: () => api.get<PagedList<VendorItem>>(`/asset/vendors${qs({ includeInactive: inactive, page: 1, pageSize: 500 })}`),
  });
  const all = list.data?.items ?? [];
  const rows = sortRows(all.filter((v) => matches(v, search)), sort, (v, by) => ({
    name: v.name, code: v.code, contact: v.contactName, city: v.city, registration: v.taxNumber, rating: v.rating,
    assets: v.assetCount, active: v.isActive, changed: v.changedAt,
  })[by]);

  return (
    <>
      <MasterToolbar plural="vendors" singular="vendor" views={['table', 'history']} view={view} onView={setView} search={search} onSearch={setSearch}
        busy={list.isFetching} searchHint="Find a vendor by code, name, contact, city or registration no." inactive={inactive} onInactive={setInactive}>
        <button type="button" className="btn" disabled={!rows.length} onClick={() => setPrinting(true)}>Print labels</button>
        {canManage && <button type="button" className="btn primary" onClick={() => setOpen('new')}>New vendor</button>}
      </MasterToolbar>
      {printing && <PrintLabelsDialog source="Vendor" rows={vendorRows(rows, user?.tenantName ?? '')} onClose={() => setPrinting(false)} />}
      {view === 'history' && <MasterHistory module="Asset" entityType="Vendor" noun="vendors" />}
      {view === 'table' && (
        <>
          <ErrorAlert error={list.error} />
          <div className="table-wrap">
            <table className="t clickable">
              <thead><tr>
                <SortTh label="Vendor" by="name" sort={sort} onSort={setSort} />
                <SortTh label="Code" by="code" sort={sort} onSort={setSort} />
                <SortTh label="Contact" by="contact" sort={sort} onSort={setSort} />
                <SortTh label="City" by="city" sort={sort} onSort={setSort} />
                <SortTh label="Registration no. 1" by="registration" sort={sort} onSort={setSort} />
                <SortTh label="Rating" by="rating" sort={sort} onSort={setSort} />
                <SortTh label="Assets" by="assets" sort={sort} onSort={setSort} />
                <SortTh label="Status" by="active" sort={sort} onSort={setSort} />
                <SortTh label="Last changed" by="changed" sort={sort} onSort={setSort} />
              </tr></thead>
              <tbody>
                {rows.map((v) => (
                  <tr key={v.code} tabIndex={0} onClick={() => setOpen(v)} onKeyDown={(e) => e.key === 'Enter' && setOpen(v)}>
                    <td><strong>{v.name}</strong>{v.isCustomer && <span className="chip-mini" title="Also a customer"> Customer</span>}</td>
                    <td className="num">{v.code}</td>
                    <td>{v.contactName}<div className="help">{[v.email, v.phone].filter(Boolean).join(' · ')}</div></td>
                    <td>{v.city}{v.state && <div className="help">{v.state}</div>}</td>
                    <td className="num">{v.taxNumber}</td>
                    <td>{v.rating ? `${v.rating} / 5` : ''}</td>
                    <td>{v.assetCount}</td>
                    <td><ActiveChip active={v.isActive} /></td>
                    <td><ChangedCell by={v.changedBy} at={v.changedAt} /></td>
                  </tr>
                ))}
              </tbody>
            </table>
            {all.length === 0 && !list.isLoading && <div className="empty">No vendors yet.</div>}
            {all.length > 0 && rows.length === 0 && <div className="empty">No vendor matches "{search.trim()}".</div>}
          </div>
        </>
      )}
      {open && <VendorDialog item={open === 'new' ? null : open} onClose={() => setOpen(null)} />}
    </>
  );
}

type TextKey = 'name' | 'contactName' | 'email' | 'phone' | 'taxNumber' | 'registrationNo2' | 'registrationNo3'
  | 'addressLine1' | 'addressLine2' | 'city' | 'state' | 'postalCode' | 'country' | 'notes';

export function VendorDialog({ item, onClose, onSaved }: { item: VendorItem | null; onClose: () => void; onSaved?: (code: string) => void }) {
  const { can } = useAuth();
  const canManage = can(MANAGE);
  const queryClient = useQueryClient();
  type VendorTab = 'vendor' | 'address' | 'registration' | 'options' | 'history';
  const [tab, setTab] = useState<VendorTab>('vendor');
  const t = (v: string | null | undefined) => v ?? '';
  const [f, setF] = useState({
    code: t(item?.code), name: t(item?.name), contactName: t(item?.contactName), email: t(item?.email), phone: t(item?.phone),
    taxNumber: t(item?.taxNumber), registrationNo2: t(item?.registrationNo2), registrationNo3: t(item?.registrationNo3),
    addressLine1: t(item?.addressLine1), addressLine2: t(item?.addressLine2), city: t(item?.city), state: t(item?.state),
    postalCode: t(item?.postalCode), country: t(item?.country), notes: t(item?.notes),
    rating: item?.rating ? String(item.rating) : '', amount: item?.amount != null ? String(item.amount) : '', locationCode: t(item?.locationCode),
    isCustomer: item?.isCustomer ?? false, showInTicketReportedBy: item?.showInTicketReportedBy ?? false, createUser: item?.createUser ?? false,
    isActive: item?.isActive ?? true,
  });
  const blank = (s: string) => s.trim() || null;
  const amount = f.amount.trim() === '' ? null : Number(f.amount);
  const amountInvalid = amount !== null && (!Number.isFinite(amount) || amount < 0);
  const save = useMutation({
    mutationFn: () => api.put(`/asset/vendors/${encodeURIComponent(f.code)}`, {
      name: f.name.trim(), contactName: blank(f.contactName), email: blank(f.email), phone: blank(f.phone),
      taxNumber: blank(f.taxNumber), registrationNo2: blank(f.registrationNo2), registrationNo3: blank(f.registrationNo3),
      addressLine1: blank(f.addressLine1), addressLine2: blank(f.addressLine2), city: blank(f.city), state: blank(f.state),
      postalCode: blank(f.postalCode), country: blank(f.country), rating: f.rating ? Number(f.rating) : null, amount,
      locationCode: blank(f.locationCode), notes: blank(f.notes), isCustomer: f.isCustomer, showInTicketReportedBy: f.showInTicketReportedBy,
      createUser: f.createUser, isActive: f.isActive, rowVersion: item?.rowVersion ?? null,
    }),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['asset-vendors'] });
      await queryClient.invalidateQueries({ queryKey: ['asset-vendors-all'] });
      await queryClient.invalidateQueries({ queryKey: ['lookup'] });
      await queryClient.invalidateQueries({ queryKey: ['master-history'] });
      onSaved?.(f.code);
      onClose();
    },
  });
  const text = (key: TextKey, label: string, opts: { type?: string; max?: number; required?: boolean } = {}) => (
    <label className="field">
      <span className="label">{label}{opts.required && <span className="req">*</span>}</span>
      <input className="input" type={opts.type ?? 'text'} value={f[key]} disabled={!canManage} maxLength={opts.max ?? 200} onChange={(e) => setF({ ...f, [key]: e.target.value })} />
    </label>
  );
  const flag = (key: 'isCustomer' | 'showInTicketReportedBy' | 'createUser' | 'isActive', label: string, help?: string) => (
    <label className="check"><input type="checkbox" checked={f[key]} disabled={!canManage} onChange={(e) => setF({ ...f, [key]: e.target.checked })} /> {label}{help && <span className="help"> · {help}</span>}</label>
  );

  const vendorTabs: TabItem<VendorTab>[] = [
    { id: 'vendor', label: 'Vendor', flagged: !f.name.trim() || !CODE.test(f.code) },
    { id: 'address', label: 'Address' },
    { id: 'registration', label: 'Registration and amount', flagged: amountInvalid },
    { id: 'options', label: 'Options' },
    ...(item ? [{ id: 'history' as const, label: 'History' }] : []),
  ];

  return (
    <Dialog title={item ? item.name : 'Add vendor or customer'} onClose={onClose} variant="drawer"
      footer={canManage ? <><TabSteps tabs={vendorTabs} value={tab} onChange={setTab} /><span className="spacer" /><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className="btn primary" disabled={save.isPending || !CODE.test(f.code) || !f.name.trim() || amountInvalid} onClick={() => save.mutate()}>Save</button></> : undefined}>
      <Tabs numbered tabs={vendorTabs} value={tab} onChange={setTab} label="Vendor sections" />
      <ErrorAlert error={save.error} />
      {tab === 'vendor' && (
          <div className="row2">
            <CodeField value={f.code} onChange={(code) => setF({ ...f, code })} locked={!!item} />
            {text('name', 'Vendor name', { required: true })}
            {text('contactName', 'Contact person name')}
            {text('email', 'Email address', { type: 'email', max: 256 })}
            {text('phone', 'Contact phone number', { type: 'tel', max: 50 })}
            <label className="field">
              <span className="label">Vendor rating</span>
              <select className="input" value={f.rating} disabled={!canManage} onChange={(e) => setF({ ...f, rating: e.target.value })}>
                <option value="">Select an option</option>
                {VENDOR_RATINGS.map((r) => <option key={r.value} value={r.value}>{r.label}</option>)}
              </select>
            </label>
          </div>
      )}
      {tab === 'address' && (
        <>
          <div className="row2">
            {text('addressLine1', 'Address line 1')}
            {text('addressLine2', 'Address line 2')}
            {text('city', 'City', { max: 100 })}
            {text('state', 'State', { max: 100 })}
            {text('postalCode', 'ZIP / postal code', { max: 20 })}
            {text('country', 'Country', { max: 100 })}
          </div>
          <MasterSelect canAdd master="locations" label="Location" emptyLabel="No location" value={f.locationCode} disabled={!canManage} onChange={(v) => setF({ ...f, locationCode: v })} />
        </>
      )}
      {tab === 'registration' && (
          <div className="row2">
            {text('taxNumber', 'Govt. registration no. 1', { max: 50 })}
            {text('registrationNo2', 'Govt. registration no. 2', { max: 50 })}
            {text('registrationNo3', 'Govt. registration no. 3', { max: 50 })}
            <label className="field">
              <span className="label">Vendor amount (₹)</span>
              <input className="input num" inputMode="decimal" value={f.amount} disabled={!canManage} aria-invalid={amountInvalid} onChange={(e) => setF({ ...f, amount: e.target.value })} />
              {amountInvalid ? <span className="error-text">Enter an amount of 0 or more.</span> : amount !== null && <span className="help">{money.format(amount)}</span>}
            </label>
          </div>
      )}
      {tab === 'options' && (
        <>
          <div className="stack-checks">
            {flag('isCustomer', 'Customer?', 'this party also buys from you')}
            {flag('showInTicketReportedBy', 'Show in Ticket "Reported by"')}
            {flag('createUser', 'Create user for this vendor?', 'recorded now; the sign-in itself is set up under Users')}
            {flag('isActive', 'Active')}
          </div>
          <label className="field"><span className="label">Notes</span><textarea className="textarea" value={f.notes} disabled={!canManage} maxLength={2000} onChange={(e) => setF({ ...f, notes: e.target.value })} /></label>
        </>
      )}
      {tab === 'history' && item && <HistoryPanel module="Asset" entityType="Vendor" entityId={item.code} />}
    </Dialog>
  );
}
