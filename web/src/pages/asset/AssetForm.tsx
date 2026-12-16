import { useEffect, useMemo, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ApiError, api } from '../../api/client';
import { CLASSIFICATIONS, CONDITIONS, dateOnly, type AssetDetails, type AssetTypeItem, type VendorItem } from '../../api/asset';
import type { FormVersionDefinition, PagedList, RecordData } from '../../api/types';
import { MasterSelect } from '../../components/SearchSelect';
import { Dialog, ErrorAlert } from '../../components/ui';
import { initialData, missingRequired, toPayload } from '../../forms/definition';
import { RecordForm } from '../../forms/RecordForm';
import { useLookups } from '../../forms/useLookups';

interface Fields {
  assetTag: string;
  name: string;
  typeCode: string;
  classification: string;
  serialNumber: string;
  manufacturer: string;
  model: string;
  description: string;
  condition: string;
  locationCode: string;
  departmentCode: string;
  vendorCode: string;
  purchaseDate: string;
  purchaseCost: string;
  currencyCode: string;
  invoiceNumber: string;
  purchaseOrderNo: string;
  warrantyStart: string;
  warrantyExpiry: string;
  warrantyNotes: string;
}

function fromAsset(a: AssetDetails | undefined): Fields {
  return {
    assetTag: a?.assetTag ?? '',
    name: a?.name ?? '',
    typeCode: a?.typeCode ?? '',
    classification: a?.classification ?? 'Fixed',
    serialNumber: a?.serialNumber ?? '',
    manufacturer: a?.manufacturer ?? '',
    model: a?.model ?? '',
    description: a?.description ?? '',
    condition: a?.condition ?? 'New',
    locationCode: a?.locationCode ?? '',
    departmentCode: a?.departmentCode ?? '',
    vendorCode: a?.vendorCode ?? '',
    purchaseDate: dateOnly(a?.purchaseDate),
    purchaseCost: a?.purchaseCost?.toString() ?? '',
    currencyCode: a?.currencyCode ?? '',
    invoiceNumber: a?.invoiceNumber ?? '',
    purchaseOrderNo: a?.purchaseOrderNo ?? '',
    warrantyStart: dateOnly(a?.warrantyStart),
    warrantyExpiry: dateOnly(a?.warrantyExpiry),
    warrantyNotes: a?.warrantyNotes ?? '',
  };
}

function parseExtra(json: string | null | undefined): RecordData {
  if (!json) return {};
  try {
    const v = JSON.parse(json) as unknown;
    return v && typeof v === 'object' && !Array.isArray(v) ? (v as RecordData) : {};
  } catch {
    return {};
  }
}

const blank = (s: string) => (s.trim() === '' ? null : s.trim());

/** Register a new asset (no `asset`) or change an existing one's details. */
export function AssetForm({ asset, onClose, onSaved }: { asset?: AssetDetails; onClose: () => void; onSaved: (a: AssetDetails) => void }) {
  const queryClient = useQueryClient();
  const [f, setF] = useState<Fields>(() => fromAsset(asset));
  const [extra, setExtra] = useState<RecordData>(() => parseExtra(asset?.extraJson));
  const [extraErrors, setExtraErrors] = useState<Record<string, string>>({});
  const set = (patch: Partial<Fields>) => setF((x) => ({ ...x, ...patch }));

  const types = useQuery({ queryKey: ['asset-types'], queryFn: () => api.get<AssetTypeItem[]>('/asset/types') });
  const vendors = useQuery({ queryKey: ['asset-vendors-all'], queryFn: () => api.get<PagedList<VendorItem>>('/asset/vendors?pageSize=200') });
  const type = types.data?.find((t) => t.code === f.typeCode);
  const form = useQuery({
    queryKey: ['definition', type?.formCode],
    queryFn: () => api.get<FormVersionDefinition>(`/forms/${type!.formCode}/definition`),
    enabled: !!type?.formCode,
    retry: false,
  });
  const extraForm = form.data?.definition;
  const lookups = useLookups(extraForm);

  // A new asset starts with the custom-field defaults of its type's form.
  useEffect(() => {
    if (!asset && extraForm) setExtra((x) => ({ ...initialData(extraForm), ...x }));
  }, [asset, extraForm]);

  const save = useMutation({
    mutationFn: () => {
      const body = {
        name: f.name.trim(),
        typeCode: f.typeCode,
        classification: f.classification,
        serialNumber: blank(f.serialNumber),
        manufacturer: blank(f.manufacturer),
        model: blank(f.model),
        description: blank(f.description),
        condition: f.condition,
        vendorCode: blank(f.vendorCode),
        purchaseDate: blank(f.purchaseDate),
        purchaseCost: f.purchaseCost.trim() === '' ? null : Number(f.purchaseCost),
        currencyCode: blank(f.currencyCode.toUpperCase()),
        invoiceNumber: blank(f.invoiceNumber),
        purchaseOrderNo: blank(f.purchaseOrderNo),
        warrantyStart: blank(f.warrantyStart),
        warrantyExpiry: blank(f.warrantyExpiry),
        warrantyNotes: blank(f.warrantyNotes),
        customFields: extraForm ? toPayload(extraForm, extra) : Object.keys(extra).length ? extra : null,
      };
      return asset
        ? api.put<AssetDetails>(`/asset/assets/${encodeURIComponent(asset.assetTag)}`, { ...body, rowVersion: asset.rowVersion })
        : api.post<AssetDetails>('/asset/assets', { ...body, assetTag: blank(f.assetTag.toUpperCase()), locationCode: blank(f.locationCode), departmentCode: blank(f.departmentCode) });
    },
    onSuccess: async (saved) => {
      await queryClient.invalidateQueries({ queryKey: ['assets'] });
      queryClient.setQueryData(['asset', saved.assetTag], saved);
      onSaved(saved);
    },
  });

  const err = (field: string) => (save.error instanceof ApiError ? save.error.forField(field)[0]?.message : undefined);
  const groups = useMemo(() => {
    const map = new Map<string, AssetTypeItem[]>();
    for (const t of types.data ?? []) if (t.isActive || t.code === f.typeCode) map.set(t.categoryName, [...(map.get(t.categoryName) ?? []), t]);
    return [...map.entries()];
  }, [types.data, f.typeCode]);

  function submit() {
    if (extraForm) {
      const missing = missingRequired(extraForm, extra);
      setExtraErrors(missing);
      if (Object.keys(missing).length) return;
    }
    save.mutate();
  }

  const input = (key: keyof Fields, label: string, opts: { type?: string; required?: boolean; mono?: boolean; max?: number } = {}) => (
    <label className="field">
      <span className="label">{label}{opts.required && <span className="req">*</span>}</span>
      <input className={opts.mono ? 'input mono' : 'input'} type={opts.type ?? 'text'} value={f[key]} maxLength={opts.max} aria-invalid={!!err(key)} onChange={(e) => set({ [key]: e.target.value } as Partial<Fields>)} />
      {err(key) && <span className="error-text">{err(key)}</span>}
    </label>
  );

  return (
    <Dialog
      title={asset ? `Edit ${asset.assetTag}` : 'Register an asset'}
      onClose={onClose}
      variant="wide"
      footer={<><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className="btn primary" disabled={save.isPending || !f.name.trim() || !f.typeCode} onClick={submit}>{save.isPending ? 'Saving…' : asset ? 'Save changes' : 'Register'}</button></>}
    >
      <ErrorAlert error={save.error ?? types.error} />
      <h3 className="panel-title">Identity</h3>
      <div className="row3">
        {!asset && (
          <label className="field">
            <span className="label">Asset tag</span>
            <input className="input mono" value={f.assetTag} placeholder="Generated if left empty" onChange={(e) => set({ assetTag: e.target.value.toUpperCase() })} maxLength={60} />
          </label>
        )}
        {input('name', 'Name', { required: true, max: 200 })}
        <label className="field">
          <span className="label">Asset type<span className="req">*</span></span>
          <select className="select" value={f.typeCode} aria-invalid={!!err('typeCode')} onChange={(e) => set({ typeCode: e.target.value })}>
            <option value="">Choose a type</option>
            {groups.map(([cat, list]) => (
              <optgroup key={cat} label={cat}>
                {list.map((t) => <option key={t.code} value={t.code}>{t.name}</option>)}
              </optgroup>
            ))}
          </select>
          {types.data?.length === 0 && <span className="help">No asset types yet. Add them under Asset setup.</span>}
        </label>
        <label className="field">
          <span className="label">Classification</span>
          <select className="select" value={f.classification} onChange={(e) => set({ classification: e.target.value })}>
            {CLASSIFICATIONS.map((c) => <option key={c}>{c}</option>)}
          </select>
        </label>
        {input('serialNumber', 'Serial number', { mono: true, max: 100 })}
        {input('manufacturer', 'Manufacturer', { max: 100 })}
        {input('model', 'Model', { max: 100 })}
        <label className="field">
          <span className="label">Condition</span>
          <select className="select" value={f.condition} onChange={(e) => set({ condition: e.target.value })}>
            {CONDITIONS.map((c) => <option key={c}>{c}</option>)}
          </select>
        </label>
      </div>
      <label className="field"><span className="label">Description</span><textarea className="textarea" value={f.description} maxLength={1000} onChange={(e) => set({ description: e.target.value })} /></label>

      {!asset && (
        <>
          <h3 className="panel-title">Where it is</h3>
          <div className="row3">
            <MasterSelect master="locations" label="Location" value={f.locationCode} onChange={(v) => set({ locationCode: v })} />
            <MasterSelect master="departments" label="Department" value={f.departmentCode} onChange={(v) => set({ departmentCode: v })} />
          </div>
          <p className="help">New assets start in store. Use Allocate on the asset page to give it to someone.</p>
        </>
      )}

      <h3 className="panel-title">Purchase and warranty</h3>
      <div className="row3">
        <label className="field">
          <span className="label">Vendor</span>
          <select className="select" value={f.vendorCode} onChange={(e) => set({ vendorCode: e.target.value })}>
            <option value="">None</option>
            {vendors.data?.items.filter((v) => v.isActive || v.code === f.vendorCode).map((v) => <option key={v.code} value={v.code}>{v.name}</option>)}
          </select>
        </label>
        {input('purchaseDate', 'Purchase date', { type: 'date' })}
        {input('purchaseCost', 'Purchase cost', { type: 'number' })}
        {input('currencyCode', 'Currency', { mono: true, max: 3 })}
        {input('invoiceNumber', 'Invoice number', { max: 50 })}
        {input('purchaseOrderNo', 'Purchase order', { max: 50 })}
        {input('warrantyStart', 'Warranty start', { type: 'date' })}
        {input('warrantyExpiry', 'Warranty end', { type: 'date' })}
      </div>
      <label className="field"><span className="label">Warranty notes</span><input className="input" value={f.warrantyNotes} maxLength={500} onChange={(e) => set({ warrantyNotes: e.target.value })} /></label>

      {extraForm && (
        <div className="panel stack">
          <h3 className="panel-title">{type?.name} details</h3>
          <RecordForm definition={extraForm} data={extra} onChange={setExtra} errors={extraErrors} lookups={lookups} />
        </div>
      )}
      {type?.formCode && form.isError && <p className="help">The custom fields form {type.formCode} is not published yet, so only the standard fields are shown.</p>}
    </Dialog>
  );
}
