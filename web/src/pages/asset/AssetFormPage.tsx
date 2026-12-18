import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useNavigate, useParams } from 'react-router';
import { ApiError, api, blobUrl, upload } from '../../api/client';
import { CONDITIONS, dateOnly, linkedAssets, type AssetDetails, type AssetListItem, type AssigneeItem } from '../../api/asset';
import { qs, type TenantSettings } from '../../api/platform';
import type { PagedList } from '../../api/types';
import { MasterSelect, SearchSelect, type SelectItem } from '../../components/SearchSelect';
import { ErrorAlert, useDebounced } from '../../components/ui';
import { MASTER_HOME, MASTER_LISTS, useLookupList, type MasterKind } from '../../forms/masters';

/** Every text box of the form, as typed. Numbers stay text until saved. */
interface Fields {
  assetTag: string;
  name: string;
  categoryCode: string;
  locationCode: string;
  statusCode: string;
  latitude: string;
  longitude: string;
  cwipInvoiceId: string;
  condition: string;
  brandCode: string;
  modelCode: string;
  serialNumber: string;
  description: string;
  linkedAssetTags: string[];
  vendorCode: string;
  purchaseOrderNo: string;
  invoiceNumber: string;
  invoiceDate: string;
  purchaseDate: string;
  purchaseCost: string;
  capitalizationPrice: string;
  capitalizationDate: string;
  endOfLife: string;
  depreciationPercent: string;
  accumulatedDepreciation: string;
  scrapValue: string;
  incomeTaxDepreciationPercent: string;
  departmentCode: string;
  assignedTo: string;
  remarks: string;
  warrantyVendorCode: string;
  amcVendorCode: string;
  warrantyStart: string;
  warrantyExpiry: string;
  amcStart: string;
  amcEnd: string;
  insuranceStart: string;
  insuranceEnd: string;
}

const num = (v: number | null | undefined) => (v === null || v === undefined ? '' : String(v));

function fromAsset(a: AssetDetails | undefined): Fields {
  return {
    assetTag: a?.assetTag ?? '',
    name: a?.name ?? '',
    categoryCode: a?.categoryCode ?? '',
    locationCode: a?.locationCode ?? '',
    statusCode: a?.statusCode ?? '',
    latitude: num(a?.latitude),
    longitude: num(a?.longitude),
    cwipInvoiceId: a?.cwipInvoiceId ?? '',
    condition: a?.condition ?? 'New',
    brandCode: a?.brandCode ?? '',
    modelCode: a?.modelCode ?? '',
    serialNumber: a?.serialNumber ?? '',
    description: a?.description ?? '',
    linkedAssetTags: linkedAssets(a?.linkedAssetsJson).map((x) => x.assetTag),
    vendorCode: a?.vendorCode ?? '',
    purchaseOrderNo: a?.purchaseOrderNo ?? '',
    invoiceNumber: a?.invoiceNumber ?? '',
    invoiceDate: dateOnly(a?.invoiceDate),
    purchaseDate: dateOnly(a?.purchaseDate),
    purchaseCost: num(a?.purchaseCost),
    capitalizationPrice: num(a?.capitalizationPrice),
    capitalizationDate: dateOnly(a?.capitalizationDate),
    endOfLife: dateOnly(a?.endOfLife),
    depreciationPercent: num(a?.depreciationPercent),
    accumulatedDepreciation: num(a?.accumulatedDepreciation),
    scrapValue: num(a?.scrapValue),
    incomeTaxDepreciationPercent: num(a?.incomeTaxDepreciationPercent),
    departmentCode: a?.departmentCode ?? '',
    assignedTo: a?.assignedUserName ?? '',
    remarks: a?.remarks ?? '',
    warrantyVendorCode: a?.warrantyVendorCode ?? '',
    amcVendorCode: a?.amcVendorCode ?? '',
    warrantyStart: dateOnly(a?.warrantyStart),
    warrantyExpiry: dateOnly(a?.warrantyExpiry),
    amcStart: dateOnly(a?.amcStart),
    amcEnd: dateOnly(a?.amcEnd),
    insuranceStart: dateOnly(a?.insuranceStart),
    insuranceEnd: dateOnly(a?.insuranceEnd),
  };
}

const text = (s: string) => (s.trim() === '' ? null : s.trim());
const decimal = (s: string) => (s.trim() === '' ? null : Number(s));

/** The form's sections, shown as tabs in this order. */
/** Which tab each saved field is on, to point at a field the server refused. */
const FIELD_TAB: Record<string, SectionId> = {
  name: 'details', assetTag: 'details', categoryCode: 'details', locationCode: 'details', statusCode: 'details', latitude: 'details', longitude: 'details', cwipInvoiceId: 'details',
  condition: 'additional', brandCode: 'additional', modelCode: 'additional', serialNumber: 'additional', description: 'additional', linkedAssetTags: 'additional',
  vendorCode: 'purchase', purchaseOrderNo: 'purchase', invoiceNumber: 'purchase', invoiceDate: 'purchase', purchaseDate: 'purchase', purchaseCost: 'purchase',
  capitalizationPrice: 'financial', capitalizationDate: 'financial', endOfLife: 'financial', depreciationPercent: 'financial', accumulatedDepreciation: 'financial', scrapValue: 'financial', incomeTaxDepreciationPercent: 'financial',
  departmentCode: 'allotment', assignedTo: 'allotment', remarks: 'allotment',
  warrantyVendorCode: 'warranty', amcVendorCode: 'warranty', warrantyStart: 'warranty', warrantyExpiry: 'warranty', amcStart: 'warranty', amcEnd: 'warranty', insuranceStart: 'warranty', insuranceEnd: 'warranty',
};

const SECTIONS = [
  { id: 'details', title: 'Asset details', hint: 'Required' },
  { id: 'additional', title: 'Additional information' },
  { id: 'purchase', title: 'Purchase information' },
  { id: 'financial', title: 'Financial information', hint: 'Depreciation' },
  { id: 'allotment', title: 'Allotment' },
  { id: 'warranty', title: 'Warranty & AMC' },
] as const;
type SectionId = (typeof SECTIONS)[number]['id'];
const IMAGE_TYPES = 'image/png,image/jpeg,image/webp';
const MAX_IMAGE = 5 * 1024 * 1024;
const MAX_FILE = 20 * 1024 * 1024;

/** Add a new asset (/assets/new) or change one (/assets/:tag/edit). */
export function AssetFormPage() {
  const { tag } = useParams();
  const existing = useQuery({
    queryKey: ['asset', tag],
    queryFn: () => api.get<AssetDetails>(`/asset/assets/${encodeURIComponent(tag!)}`),
    enabled: !!tag,
  });
  if (tag && existing.isLoading) return <div className="empty">Loading asset…</div>;
  if (tag && !existing.data) return <><ErrorAlert error={existing.error} /><p><Link to="/assets">Back to the asset register</Link></p></>;
  return <AssetFormBody key={existing.data?.rowVersion ?? 'new'} asset={existing.data} />;
}

function AssetFormBody({ asset }: { asset?: AssetDetails }) {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [f, setF] = useState<Fields>(() => fromAsset(asset));
  const set = (patch: Partial<Fields>) => setF((x) => ({ ...x, ...patch }));
  const [image, setImage] = useState<File | null>(null);
  const [files, setFiles] = useState<File[]>([]);
  const [localError, setLocalError] = useState<string | null>(null);
  const [geoBusy, setGeoBusy] = useState(false);
  const [tab, setTab] = useState<SectionId>('details');
  const step = (by: number) => {
    const i = SECTIONS.findIndex((x) => x.id === tab) + by;
    const next = SECTIONS[Math.min(SECTIONS.length - 1, Math.max(0, i))];
    if (next) setTab(next.id);
  };

  const settings = useQuery({ queryKey: ['settings'], queryFn: () => api.get<TenantSettings | { values: TenantSettings }>('/platform/settings'), retry: false, staleTime: 300_000 });
  const tenantSettings = settings.data && 'values' in settings.data ? settings.data.values : settings.data;
  const currency = asset?.currencyCode ?? tenantSettings?.currencyCode ?? '';

  // Statuses: discarded ones are set from the asset page (Change status / Dispose), so they are not offered here.
  const statuses = useLookupList(MASTER_LISTS.statuses);
  const discarded = useMemo(() => new Set((statuses.data ?? []).filter((s) => s.hint?.startsWith('Discarded') && s.code !== asset?.statusCode).map((s) => s.code)), [statuses.data, asset?.statusCode]);
  const chosenStatus = statuses.data?.find((s) => s.code === f.statusCode);
  const allotted = chosenStatus?.hint?.startsWith('Allotted') ?? false;

  function useMyLocation() {
    if (!navigator.geolocation) return setLocalError('This browser cannot share its location.');
    setGeoBusy(true);
    navigator.geolocation.getCurrentPosition(
      (p) => { setGeoBusy(false); set({ latitude: p.coords.latitude.toFixed(6), longitude: p.coords.longitude.toFixed(6) }); },
      () => { setGeoBusy(false); setLocalError('The location could not be read. Allow location access, or type the latitude and longitude.'); },
      { enableHighAccuracy: true, timeout: 10_000 },
    );
  }

  const save = useMutation({
    mutationFn: async (another: boolean) => {
      const body = {
        name: f.name.trim(),
        categoryCode: f.categoryCode,
        statusCode: text(f.statusCode),
        locationCode: text(f.locationCode),
        departmentCode: text(f.departmentCode),
        assignedTo: text(f.assignedTo),
        latitude: decimal(f.latitude),
        longitude: decimal(f.longitude),
        cwipInvoiceId: text(f.cwipInvoiceId),
        condition: f.condition,
        brandCode: text(f.brandCode),
        modelCode: text(f.modelCode),
        serialNumber: text(f.serialNumber),
        description: text(f.description),
        linkedAssetTags: f.linkedAssetTags,
        vendorCode: text(f.vendorCode),
        purchaseOrderNo: text(f.purchaseOrderNo),
        invoiceNumber: text(f.invoiceNumber),
        invoiceDate: text(f.invoiceDate),
        purchaseDate: text(f.purchaseDate),
        purchaseCost: decimal(f.purchaseCost),
        capitalizationPrice: decimal(f.capitalizationPrice),
        capitalizationDate: text(f.capitalizationDate),
        endOfLife: text(f.endOfLife),
        depreciationPercent: decimal(f.depreciationPercent),
        accumulatedDepreciation: decimal(f.accumulatedDepreciation),
        scrapValue: decimal(f.scrapValue),
        incomeTaxDepreciationPercent: decimal(f.incomeTaxDepreciationPercent),
        remarks: text(f.remarks),
        warrantyVendorCode: text(f.warrantyVendorCode),
        amcVendorCode: text(f.amcVendorCode),
        warrantyStart: text(f.warrantyStart),
        warrantyExpiry: text(f.warrantyExpiry),
        amcStart: text(f.amcStart),
        amcEnd: text(f.amcEnd),
        insuranceStart: text(f.insuranceStart),
        insuranceEnd: text(f.insuranceEnd),
      };
      const saved = asset
        ? await api.put<AssetDetails>(`/asset/assets/${encodeURIComponent(asset.assetTag)}`, { ...body, rowVersion: asset.rowVersion })
        : await api.post<AssetDetails>('/asset/assets', { ...body, assetTag: text(f.assetTag.toUpperCase()) });
      const base = `/asset/assets/${encodeURIComponent(saved.assetTag)}/documents`;
      if (image) await upload(base, image, { category: 'Image' });
      for (const file of files) await upload(base, file, { category: 'Document' });
      return { saved, another };
    },
    onSuccess: async ({ saved, another }) => {
      await queryClient.invalidateQueries({ queryKey: ['assets'] });
      await queryClient.invalidateQueries({ queryKey: ['asset', saved.assetTag] });
      await queryClient.invalidateQueries({ queryKey: ['documents'] });
      if (another) {
        setF({ ...fromAsset(undefined), categoryCode: f.categoryCode, locationCode: f.locationCode, statusCode: f.statusCode });
        setImage(null);
        setFiles([]);
        setTab('details');
        window.scrollTo({ top: 0 });
      } else {
        navigate(`/assets/${encodeURIComponent(saved.assetTag)}`);
      }
    },
  });

  const err = (field: string) => (save.error instanceof ApiError ? save.error.forField(field)[0]?.message : undefined);
  const errorTabs = useMemo(() => {
    const out = new Set<SectionId>();
    if (save.error instanceof ApiError) for (const [field, id] of Object.entries(FIELD_TAB)) if (save.error.forField(field).length) out.add(id);
    return out;
  }, [save.error]);
  // A refused field on another tab: open that tab so the message is seen.
  useEffect(() => {
    const first = SECTIONS.find((x) => errorTabs.has(x.id));
    if (first) setTab((t) => (errorTabs.has(t) ? t : first.id));
  }, [errorTabs]);
  const missing = !f.name.trim() || !f.categoryCode || !f.locationCode || (allotted && !f.assignedTo);

  const input = (key: keyof Fields, label: string, opts: { type?: string; required?: boolean; max?: number; prefix?: string; suffix?: string; placeholder?: string; full?: boolean; help?: string } = {}) => (
    <label className={opts.full ? 'field af-full' : 'field'}>
      <span className="label">{label}{opts.required && <span className="req">*</span>}</span>
      <span className={opts.prefix || opts.suffix ? 'af-affix' : undefined}>
        {opts.prefix && <span className="af-pre">{opts.prefix}</span>}
        <input
          className="input"
          type={opts.type ?? 'text'}
          inputMode={opts.type === 'number' ? 'decimal' : undefined}
          step={opts.type === 'number' ? 'any' : undefined}
          value={f[key] as string}
          maxLength={opts.max}
          placeholder={opts.placeholder}
          aria-invalid={!!err(key)}
          onChange={(e) => set({ [key]: e.target.value } as Partial<Fields>)}
        />
        {opts.suffix && <span className="af-suf">{opts.suffix}</span>}
      </span>
      {opts.help && <span className="help">{opts.help}</span>}
      {err(key) && <span className="error-text">{err(key)}</span>}
    </label>
  );

  // Only the open tab is drawn; the others keep their values in the form state.
  const section = (id: SectionId, children: ReactNode) => {
    if (id !== tab) return null;
    const s = SECTIONS.find((x) => x.id === id)!;
    return <section className="af-sec" role="tabpanel" id={`af-panel-${id}`} aria-labelledby={`af-tab-${id}`} aria-label={s.title}><div className="af-body">{children}</div></section>;
  };
  const flagged = (id: SectionId) => (id === 'details' && (!f.name.trim() || !f.categoryCode || !f.locationCode)) || (id === 'allotment' && allotted && !f.assignedTo) || errorTabs.has(id);

  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs"><Link to="/assets">Asset register</Link>{asset && <> › <Link to={`/assets/${encodeURIComponent(asset.assetTag)}`}>{asset.assetTag}</Link></>}</p>
          <h1 className="page-title">{asset ? `Edit ${asset.name}` : 'Add asset'}</h1>
          <p className="sub">Fields marked <span className="req">*</span> are required. You can save from any tab; a red dot marks a tab that still needs something.</p>
        </div>
      </div>

      <div className="af-tabs" role="tablist" aria-label="Form sections">
        {SECTIONS.map((x, i) => (
          <button key={x.id} id={`af-tab-${x.id}`} type="button" role="tab" aria-selected={tab === x.id} aria-controls={`af-panel-${x.id}`} className={tab === x.id ? 'af-tab on' : 'af-tab'} onClick={() => setTab(x.id)}>
            <span className="af-n">{i + 1}</span>{x.title}{flagged(x.id) && <span className="af-dot" title="Something to fill in or fix here" />}
          </button>
        ))}
      </div>
      <div className="af-layout">
        <div className="af-main">
          <ErrorAlert error={save.error ?? (localError ? new Error(localError) : null)} />

          {section('details', (
            <>
              {input('name', 'Asset name', { required: true, max: 200 })}
              <AssetImage asset={asset} file={image} onFile={(file) => { if (file && file.size > MAX_IMAGE) { setLocalError('Photos can be up to 5 MB.'); return; } setLocalError(null); setImage(file); }} />
              {asset
                ? <label className="field"><span className="label">Asset code</span><input className="input mono" value={asset.assetTag} disabled /></label>
                : input('assetTag', 'Asset code', { max: 60, placeholder: 'Leave blank to generate one', help: 'Printed on the barcode label. Leave blank and the next number is used.' })}
              <WithAdd master="categories">
                <MasterSelect master="categories" label="Category" required value={f.categoryCode} onChange={(v) => set({ categoryCode: v })} />
              </WithAdd>
              <WithAdd master="locations">
                <MasterSelect master="locations" label="Location" required value={f.locationCode} onChange={(v) => set({ locationCode: v })} />
              </WithAdd>
              <div className="field">
                <span className="label">Geo location</span>
                <div className="af-geo">
                  <input className="input" type="number" step="any" inputMode="decimal" placeholder="Latitude" aria-label="Latitude" value={f.latitude} aria-invalid={!!err('latitude')} onChange={(e) => set({ latitude: e.target.value })} />
                  <input className="input" type="number" step="any" inputMode="decimal" placeholder="Longitude" aria-label="Longitude" value={f.longitude} aria-invalid={!!err('longitude')} onChange={(e) => set({ longitude: e.target.value })} />
                  <button type="button" className="btn af-icon" title="Use my current location" aria-label="Use my current location" disabled={geoBusy} onClick={useMyLocation}>⌖</button>
                  {(f.latitude || f.longitude) && <button type="button" className="btn af-icon" title="Clear the location" aria-label="Clear the location" onClick={() => set({ latitude: '', longitude: '' })}>✕</button>}
                </div>
                {(err('latitude') ?? err('longitude')) && <span className="error-text">{err('latitude') ?? err('longitude')}</span>}
              </div>
              <WithAdd master="statuses">
                <MasterSelect master="statuses" label="Status" required={!!asset} emptyLabel={asset ? undefined : 'Default: In store'} exclude={discarded} value={f.statusCode} onChange={(v) => set({ statusCode: v })} />
              </WithAdd>
              {input('cwipInvoiceId', 'CWIP invoice ID', { max: 50, placeholder: 'Capital work-in-progress invoice' })}
              {allotted && <p className="help af-full">This is an allotted status, so choose the user under Allotment › Transferred to.</p>}
            </>
          ))}

          {section('additional', (
            <>
              <label className="field">
                <span className="label">Condition</span>
                <select className="select" value={f.condition} onChange={(e) => set({ condition: e.target.value })}>
                  {CONDITIONS.map((c) => <option key={c}>{c}</option>)}
                </select>
              </label>
              <WithAdd master="brands"><MasterSelect master="brands" label="Brand" value={f.brandCode} onChange={(v) => set({ brandCode: v })} /></WithAdd>
              <WithAdd master="models"><MasterSelect master="models" label="Model" value={f.modelCode} onChange={(v) => set({ modelCode: v })} /></WithAdd>
              {input('serialNumber', 'Serial no', { max: 100 })}
              <LinkedAssets own={asset?.assetTag} value={f.linkedAssetTags} known={linkedAssets(asset?.linkedAssetsJson)} onChange={(v) => set({ linkedAssetTags: v })} error={err('linkedAssetTags')} />
              <label className="field af-full">
                <span className="label">Description</span>
                <textarea className="textarea" value={f.description} maxLength={1000} onChange={(e) => set({ description: e.target.value })} />
              </label>
              <Attachments files={files} onChange={setFiles} onTooBig={(name) => setLocalError(`${name} is larger than 20 MB.`)} editing={!!asset} />
            </>
          ))}

          {section('purchase', (
            <>
              <WithAdd master="vendors"><MasterSelect master="vendors" label="Vendor name" value={f.vendorCode} onChange={(v) => set({ vendorCode: v })} /></WithAdd>
              {input('purchaseOrderNo', 'PO number', { max: 50 })}
              {input('invoiceNumber', 'Invoice no', { max: 50 })}
              {input('invoiceDate', 'Invoice date', { type: 'date' })}
              {input('purchaseDate', 'Purchase date', { type: 'date' })}
              {input('purchaseCost', 'Purchase price', { type: 'number', prefix: currency })}
            </>
          ))}

          {section('financial', (
            <>
              {input('capitalizationPrice', 'Capitalization price', { type: 'number', prefix: currency })}
              {input('capitalizationDate', 'Capitalization date', { type: 'date' })}
              {input('endOfLife', 'End of life', { type: 'date' })}
              {input('depreciationPercent', 'Depreciation %', { type: 'number', suffix: '%' })}
              {input('accumulatedDepreciation', 'Accumulated depreciation', { type: 'number', prefix: currency })}
              {input('scrapValue', 'Scrap value', { type: 'number', prefix: currency })}
              {input('incomeTaxDepreciationPercent', 'Income tax depreciation %', { type: 'number', suffix: '%' })}
            </>
          ))}

          {section('allotment', (
            <>
              <WithAdd master="departments"><MasterSelect master="departments" label="Department" value={f.departmentCode} onChange={(v) => set({ departmentCode: v })} /></WithAdd>
              <UserSelect value={f.assignedTo} required={allotted} known={asset?.assignedUserName ? { userName: asset.assignedUserName, displayName: asset.assignedUserDisplayName ?? asset.assignedUserName } : undefined} onChange={(v) => set({ assignedTo: v })} error={err('assignedTo')} />
              {input('remarks', 'Remarks', { max: 500, full: true, placeholder: 'For example: spare for the finance team' })}
            </>
          ))}

          {section('warranty', (
            <>
              <MasterSelect master="vendors" label="Warranty vendor" value={f.warrantyVendorCode} onChange={(v) => set({ warrantyVendorCode: v })} />
              <MasterSelect master="vendors" label="AMC vendor" value={f.amcVendorCode} onChange={(v) => set({ amcVendorCode: v })} />
              {input('warrantyStart', 'Warranty start date', { type: 'date' })}
              {input('warrantyExpiry', 'Warranty end date', { type: 'date' })}
              {input('amcStart', 'AMC start date', { type: 'date' })}
              {input('amcEnd', 'AMC end date', { type: 'date' })}
              {input('insuranceStart', 'Insurance start date', { type: 'date' })}
              {input('insuranceEnd', 'Insurance end date', { type: 'date' })}
            </>
          ))}
        </div>
      </div>

      <div className="af-foot">
        <button type="button" className="btn" disabled={tab === 'details'} onClick={() => step(-1)}>‹ Previous</button>
        <button type="button" className="btn" disabled={tab === 'warranty'} onClick={() => step(1)}>Next ›</button>
        <span className="help">{missing ? 'Fill in the required fields: asset name, category and location' + (allotted ? ', and the user for an allotted status' : '') + '.' : asset ? 'Changes to status, location, department or user are added to the asset history.' : 'Ready to save.'}</span>
        <button type="button" className="btn" onClick={() => navigate(asset ? `/assets/${encodeURIComponent(asset.assetTag)}` : '/assets')}>Cancel</button>
        {!asset && <button type="button" className="btn" disabled={save.isPending || missing} onClick={() => save.mutate(true)}>Save and add another</button>}
        <button type="button" className="btn primary" disabled={save.isPending || missing} onClick={() => save.mutate(false)}>{save.isPending ? 'Saving…' : asset ? 'Save changes' : 'Save asset'}</button>
      </div>
    </>
  );
}

/** A master dropdown with a "+" that opens the master's own screen in a new tab, to add a missing entry. */
function WithAdd({ master, children }: { master: MasterKind; children: ReactNode }) {
  const home = MASTER_HOME[MASTER_LISTS[master]];
  return (
    <div className="af-withadd">
      {children}
      {home && <a className="btn af-icon af-add" href={home.to} target="_blank" rel="noreferrer" title={`Add in ${home.label} (opens a new tab)`} aria-label={`Add in ${home.label}`}>+</a>}
    </div>
  );
}

function AssetImage({ asset, file, onFile }: { asset?: AssetDetails; file: File | null; onFile: (f: File | null) => void }) {
  const input = useRef<HTMLInputElement>(null);
  const [savedUrl, setSavedUrl] = useState<string | null>(null);
  const [fileUrl, setFileUrl] = useState<string | null>(null);
  const docId = asset?.imageDocumentId;
  const tag = asset?.assetTag;

  useEffect(() => {
    if (!docId || !tag) return undefined;
    let url: string | null = null;
    let live = true;
    blobUrl(`/asset/assets/${encodeURIComponent(tag)}/documents/${docId}`).then((u) => { url = u; if (live) setSavedUrl(u); else URL.revokeObjectURL(u); }).catch(() => undefined);
    return () => { live = false; if (url) URL.revokeObjectURL(url); };
  }, [docId, tag]);

  useEffect(() => {
    if (!file) { setFileUrl(null); return undefined; }
    const u = URL.createObjectURL(file);
    setFileUrl(u);
    return () => URL.revokeObjectURL(u);
  }, [file]);

  const shown = fileUrl ?? savedUrl;
  return (
    <div className="field af-photo-field">
      <span className="label">Asset image</span>
      <div className="af-photo" onDragOver={(e) => e.preventDefault()} onDrop={(e) => { e.preventDefault(); const f = e.dataTransfer.files[0]; if (f && f.type.startsWith('image/')) onFile(f); }}>
        {shown ? <img src={shown} alt="Asset" /> : <span className="help">Drop a photo here or <button type="button" className="link" onClick={() => input.current?.click()}>browse</button><br />PNG, JPG or WebP, up to 5 MB</span>}
        <input ref={input} type="file" accept={IMAGE_TYPES} hidden onChange={(e) => { onFile(e.target.files?.[0] ?? null); e.target.value = ''; }} />
      </div>
      {shown && (
        <div className="af-photo-acts">
          <button type="button" className="btn" onClick={() => input.current?.click()}>Change photo</button>
          {file && <button type="button" className="btn" onClick={() => onFile(null)}>Undo</button>}
        </div>
      )}
      {file && <span className="help">The photo is saved with the asset.</span>}
    </div>
  );
}

function Attachments({ files, onChange, onTooBig, editing }: { files: File[]; onChange: (f: File[]) => void; onTooBig: (name: string) => void; editing: boolean }) {
  const input = useRef<HTMLInputElement>(null);
  return (
    <div className="field af-full">
      <span className="label">Upload files</span>
      <div className="af-files">
        <span className="help">Additional documents: insurance, maintenance, replacements and so on.{editing && ' Files already attached are on the asset page, under Files.'}</span>
        <button type="button" className="btn" onClick={() => input.current?.click()}>Attach files</button>
        <input ref={input} type="file" multiple hidden onChange={(e) => {
          const picked = [...(e.target.files ?? [])];
          e.target.value = '';
          const big = picked.find((p) => p.size > MAX_FILE);
          if (big) onTooBig(big.name);
          onChange([...files, ...picked.filter((p) => p.size <= MAX_FILE)]);
        }} />
      </div>
      {files.length > 0 && (
        <ul className="af-filelist">
          {files.map((file, i) => (
            <li key={`${file.name}-${i}`}>{file.name} <span className="help">({Math.ceil(file.size / 1024)} KB)</span> <button type="button" className="link" onClick={() => onChange(files.filter((_, j) => j !== i))}>Remove</button></li>
          ))}
        </ul>
      )}
    </div>
  );
}

/** "Transferred to": active users, searched on the server as you type. */
function UserSelect({ value, onChange, required, known, error }: { value: string; onChange: (v: string) => void; required: boolean; known?: AssigneeItem; error?: string }) {
  const [term, setTerm] = useState('');
  const [opened, setOpened] = useState(false);
  const debounced = useDebounced(term.trim(), 250);
  const found = useQuery({
    queryKey: ['assignees', debounced],
    queryFn: () => api.get<AssigneeItem[]>(`/asset/assignees${qs({ search: debounced || undefined })}`),
    enabled: opened,
    staleTime: 60_000,
  });
  const current = useQuery({
    queryKey: ['assignees', 'names', value],
    queryFn: () => api.get<AssigneeItem[]>(`/asset/assignees${qs({ userNames: value })}`),
    enabled: !!value && known?.userName !== value,
    staleTime: 60_000,
  });
  const toItem = (u: AssigneeItem): SelectItem => ({ code: u.userName, label: u.displayName, hint: u.userName });
  const knownItems = [...(known ? [toItem(known)] : []), ...(current.data ?? []).map(toItem)];
  return (
    <div className="field">
      <span className="label">Transferred to (user){required && <span className="req">*</span>}</span>
      <SearchSelect
        items={opened ? (found.data ?? []).map(toItem) : undefined}
        loading={found.isFetching}
        value={value}
        onChange={onChange}
        emptyLabel="Nobody"
        placeholder="Choose a user"
        invalid={!!error}
        onOpen={() => setOpened(true)}
        onTermChange={setTerm}
        known={knownItems}
        more={(found.data?.length ?? 0) >= 50}
      />
      {error && <span className="error-text">{error}</span>}
    </div>
  );
}

/** "Linked assets": the chosen assets become parts of this one. Searched on the server as you type. */
function LinkedAssets({ own, value, known, onChange, error }: { own?: string; value: string[]; known: { assetTag: string; name: string }[]; onChange: (v: string[]) => void; error?: string }) {
  const [term, setTerm] = useState('');
  const [opened, setOpened] = useState(false);
  const debounced = useDebounced(term.trim(), 250);
  const found = useQuery({
    queryKey: ['assets', 'link-search', debounced],
    queryFn: () => api.get<PagedList<AssetListItem>>(`/asset/assets${qs({ search: debounced || undefined, pageSize: 30 })}`),
    enabled: opened,
    staleTime: 30_000,
  });
  const [picked, setPicked] = useState<SelectItem[]>(() => known.map((k) => ({ code: k.assetTag, label: `${k.assetTag} · ${k.name}` })));
  const items = (found.data?.items ?? []).filter((a) => a.assetTag !== own).map((a): SelectItem => ({ code: a.assetTag, label: `${a.assetTag} · ${a.name}`, hint: a.categoryName }));
  return (
    <div className="field af-full">
      <span className="label">Linked assets</span>
      <span className="help">The assets you choose are linked to this one as its parts: they are the child assets and this is the parent.</span>
      <SearchSelect
        multiple
        items={opened ? items : undefined}
        loading={found.isFetching}
        value={value}
        onChange={(codes) => { setPicked((p) => [...p, ...items.filter((i) => codes.includes(i.code) && !p.some((x) => x.code === i.code))]); onChange(codes); }}
        placeholder="Choose one or more assets"
        invalid={!!error}
        onOpen={() => setOpened(true)}
        onTermChange={setTerm}
        known={picked}
        more={(found.data?.total ?? 0) > items.length}
      />
      {error && <span className="error-text">{error}</span>}
    </div>
  );
}
