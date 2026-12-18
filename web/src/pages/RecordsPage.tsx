import { useMemo, useState, type FormEvent } from 'react';
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useNavigate, useParams } from 'react-router';
import { api, ApiError } from '../api/client';
import type { FormRecord, FormRecordChange, FormSummary, FormVersionDefinition, PagedList, RecordData } from '../api/types';
import { Dialog, ErrorAlert, Pager, SearchBox, timeAgo, useDebounced } from '../components/ui';
import { displayValue, fieldsOf, initialData, missingRequired, orderedSections, toPayload } from '../forms/definition';
import { RecordForm } from '../forms/RecordForm';
import { useLookups } from '../forms/useLookups';
import { useAuth } from '../auth/AuthContext';
import { PrintLabelsDialog } from '../labels/LazyPrint';
import { recordRows } from '../labels/rows';
import { BulkBar, BulkRunDialog, RowCheckbox, SelectAllCheckbox, selCell, useSelection } from '../components/BulkSelect';
import { useT } from '../i18n';

const PAGE_SIZE = 25;

export function RecordsPage() {
  const { code } = useParams();
  return code ? <FormRecords code={code} /> : <PickForm />;
}

function PickForm() {
  const navigate = useNavigate();
  const forms = useQuery({
    queryKey: ['forms', '', 1, 'published'],
    queryFn: () => api.get<PagedList<FormSummary>>('/configuration/forms?page=1&pageSize=100'),
  });
  const published = forms.data?.items.filter((f) => f.publishedVersionNo && f.isActive) ?? [];
  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">Workspace</p>
          <h1 className="page-title">Application setting</h1>
          <p className="sub">Choose a form to see and enter its records.</p>
        </div>
      </div>
      <ErrorAlert error={forms.error} />
      {forms.isLoading && <div className="empty">Loading forms…</div>}
      {forms.data && published.length === 0 && (
        <div className="panel empty">No published forms yet. <Link to="/forms">Design and publish a form</Link> first.</div>
      )}
      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(240px, 1fr))', gap: 16 }}>
        {published.map((f) => (
          <button key={f.code} type="button" className="panel" style={{ textAlign: 'left', cursor: 'pointer' }} onClick={() => navigate(`/records/${f.code}`)}>
            <div className="panel-title">{f.name}</div>
            <div className="help" style={{ marginTop: 4 }}>{f.module} · {f.code} · v{f.publishedVersionNo}</div>
            {f.description && <p className="sub">{f.description}</p>}
          </button>
        ))}
      </div>
    </>
  );
}

function FormRecords({ code }: { code: string }) {
  const { user } = useAuth();
  const [printing, setPrinting] = useState<FormRecord[] | null>(null);
  const t = useT();
  const queryClient = useQueryClient();
  const selection = useSelection<FormRecord>((r) => r.recordNo);
  const [deleting, setDeleting] = useState(false);
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [open, setOpen] = useState<FormRecord | 'new' | null>(null);
  const term = useDebounced(search.trim());

  const definition = useQuery({
    queryKey: ['definition', code],
    queryFn: () => api.get<FormVersionDefinition>(`/forms/${code}/definition`),
  });
  const records = useQuery({
    queryKey: ['records', code, term, page],
    queryFn: () => api.get<PagedList<FormRecord>>(`/forms/${code}/records?search=${encodeURIComponent(term)}&page=${page}&pageSize=${PAGE_SIZE}`),
    placeholderData: keepPreviousData,
    enabled: definition.isSuccess,
  });
  const def = definition.data?.definition;
  const lookups = useLookups(def, records.data?.items.map((r) => r.data) ?? []);

  // Table columns: the first five visible fields in form order.
  const columns = useMemo(() => {
    if (!def) return [];
    const ordered = [...orderedSections(def).flatMap((s) => fieldsOf(def, s.code)), ...fieldsOf(def, null)];
    return ordered.filter((f) => !f.hidden && f.type !== 'textarea').slice(0, 5);
  }, [def]);
  const searchable = def?.fields.some((f) => f.searchable);

  if (definition.error) {
    return <><p className="crumbs"><Link to="/records">Application setting</Link> / {code}</p><ErrorAlert error={definition.error} /></>;
  }

  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs"><Link to="/records">Application setting</Link> / {code}</p>
          <div className="title-row">
            <h1 className="page-title">{definition.data?.formName ?? code}</h1>
            {definition.data && <span className="chip published">Form v{definition.data.versionNo}</span>}
          </div>
          {records.data && <p className="sub">{records.data.total} record{records.data.total === 1 ? '' : 's'}</p>}
        </div>
        <div className="actions">
          <button type="button" className="btn" disabled={!def || !records.data?.items.length} onClick={() => setPrinting(records.data?.items ?? [])} title="Print barcode labels for the records on this page">Print labels</button>
          <button type="button" className="btn primary" disabled={!def} onClick={() => setOpen('new')}>New record</button>
        </div>
      </div>

      <div className="actions">
        <SearchBox busy={records.isFetching} value={search} onChange={(v) => { setSearch(v); setPage(1); }} label="Search records"
          placeholder={searchable ? 'Search by record number or searchable fields' : 'Search by record number'} />
      </div>

      <ErrorAlert error={records.error} />
      <BulkBar selection={selection} noun={t('bulk.record.noun', 'records')} actions={[
        { id: 'labels', label: t('bulk.labels', 'Generate labels'), disabled: !def, onClick: () => setPrinting(selection.items) },
        { id: 'delete', label: t('bulk.record.delete', 'Delete'), danger: true, onClick: () => setDeleting(true) },
      ]} />

      <div className="table-wrap">
        <table className="t">
          <thead>
            <tr>
              <th className="sel-col"><SelectAllCheckbox selection={selection} items={records.data?.items ?? []} /></th>
              <th>Record</th>
              {columns.map((c) => <th key={c.code}>{c.label}</th>)}
              <th>Changed</th>
            </tr>
          </thead>
          <tbody>
            {records.data?.items.map((r) => (
              <tr key={r.id} className={selection.has(r) ? 'selected' : undefined} style={{ cursor: 'pointer' }} onClick={() => setOpen(r)}>
                <td {...selCell}><RowCheckbox selection={selection} item={r} /></td>
                <td className="num"><button type="button" className="link-button" style={{ color: 'var(--accent)', padding: 0 }} onClick={(e) => { e.stopPropagation(); setOpen(r); }}>{r.recordNo}</button></td>
                {columns.map((c) => (
                  <td key={c.code}>{displayValue(c, r.data[c.code], c.lookupList ? lookups.get(c.lookupList) : undefined)}</td>
                ))}
                <td>{timeAgo(r.modifiedAt ?? r.createdAt)}{(r.modifiedByName ?? r.createdByName) && <div className="help">{r.modifiedByName ?? r.createdByName}</div>}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {(definition.isLoading || records.isLoading) && <div className="empty">Loading records…</div>}
        {records.data && records.data.items.length === 0 && (
          <div className="empty">{term ? 'No records match your search.' : 'No records yet. Choose New record to add the first one.'}</div>
        )}
        {records.data && records.data.total > 0 && <Pager busy={records.isFetching} page={page} pageSize={PAGE_SIZE} total={records.data.total} onPage={setPage} />}
      </div>

      {deleting && (
        <BulkRunDialog title={t('bulk.record.deleteTitle', 'Delete {{count}} records', { count: selection.count })} verb={(n) => t('bulk.record.deleteN', 'Delete {{count}}', { count: n })} danger
          items={selection.items} keyOf={(r) => r.recordNo} label={(r) => <span className="num">{r.recordNo}</span>}
          run={(r) => api.delete(`/forms/${code}/records/${r.id}?rowVersion=${encodeURIComponent(r.rowVersion)}`)}
          onClose={() => setDeleting(false)} onDone={async (done) => { setDeleting(false); selection.remove(done); await queryClient.invalidateQueries({ queryKey: ['records', code] }); }}>
          <p className="help">{t('bulk.record.deleteHelp', 'The selected records are removed from this form.')}</p>
        </BulkRunDialog>
      )}
      {printing && def && (
        <PrintLabelsDialog source="Form" formCode={code} rows={recordRows(printing, code, def.fields, user?.tenantName ?? '', (f) => (f.lookupList ? lookups.get(f.lookupList) : undefined))} onClose={() => setPrinting(null)} />
      )}
      {open && definition.data && (
        <RecordDrawer
          code={code}
          form={definition.data}
          record={open === 'new' ? null : open}
          lookups={lookups}
          onClose={() => setOpen(null)}
        />
      )}
    </>
  );
}

function RecordDrawer({ code, form, record, lookups, onClose }: {
  code: string;
  form: FormVersionDefinition;
  record: FormRecord | null;
  lookups: Map<string, Map<string, string>>;
  onClose: () => void;
}) {
  const queryClient = useQueryClient();
  const def = form.definition;
  const [data, setData] = useState<RecordData>(() => (record ? { ...record.data } : initialData(def)));
  const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({});
  const [tab, setTab] = useState<'details' | 'history'>('details');
  const [confirmDelete, setConfirmDelete] = useState(false);
  const olderVersion = record && record.formVersionNo !== form.versionNo;

  const save = useMutation({
    mutationFn: () => {
      const body = { data: toPayload(def, data), rowVersion: record?.rowVersion ?? null };
      return record
        ? api.put<FormRecord>(`/forms/${code}/records/${record.id}`, body)
        : api.post<FormRecord>(`/forms/${code}/records`, body);
    },
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['records', code] });
      onClose();
    },
    onError: (e) => {
      if (!(e instanceof ApiError)) return;
      const map: Record<string, string> = {};
      for (const err of e.errors) {
        const m = /^data\.(.+)$/i.exec(err.field ?? '');
        if (m) map[m[1]!] = err.message;
      }
      setFieldErrors(map);
    },
  });

  const remove = useMutation({
    mutationFn: () => api.delete(`/forms/${code}/records/${record!.id}?rowVersion=${encodeURIComponent(record!.rowVersion)}`),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['records', code] });
      onClose();
    },
  });

  function submit(e: FormEvent) {
    e.preventDefault();
    const missing = missingRequired(def, data);
    setFieldErrors(missing);
    if (Object.keys(missing).length === 0) save.mutate();
  }

  return (
    <Dialog
      variant="drawer"
      title={record ? `${record.recordNo}` : `New ${form.formName.toLowerCase()}`}
      onClose={onClose}
      footer={tab === 'details' ? (
        <>
          {record && !confirmDelete && <button type="button" className="btn danger" style={{ marginRight: 'auto' }} onClick={() => setConfirmDelete(true)}>Delete</button>}
          {confirmDelete && (
            <span className="actions" style={{ marginRight: 'auto', alignItems: 'center' }}>
              <span>Delete this record?</span>
              <button type="button" className="btn danger" disabled={remove.isPending} onClick={() => remove.mutate()}>{remove.isPending ? 'Deleting…' : 'Yes, delete'}</button>
              <button type="button" className="btn" onClick={() => setConfirmDelete(false)}>Keep</button>
            </span>
          )}
          <button type="button" className="btn" onClick={onClose}>Cancel</button>
          <button type="submit" form="record-form" className="btn primary" disabled={save.isPending}>{save.isPending ? 'Saving…' : record ? 'Save changes' : 'Create record'}</button>
        </>
      ) : undefined}
    >
      {record && (
        <div className="actions" role="tablist">
          <button type="button" role="tab" aria-selected={tab === 'details'} className={`btn small${tab === 'details' ? ' primary' : ''}`} onClick={() => setTab('details')}>Details</button>
          <button type="button" role="tab" aria-selected={tab === 'history'} className={`btn small${tab === 'history' ? ' primary' : ''}`} onClick={() => setTab('history')}>History</button>
        </div>
      )}
      {tab === 'details' ? (
        <form id="record-form" onSubmit={submit} noValidate style={{ display: 'flex', flexDirection: 'column', gap: 18 }}>
          {olderVersion && <p className="note">This record was saved with form v{record!.formVersionNo}. Saving it moves it to v{form.versionNo}.</p>}
          <ErrorAlert error={save.error ?? remove.error} />
          <RecordForm definition={def} data={data} onChange={setData} errors={fieldErrors} lookups={lookups} />
          {record && <p className="help">Created {timeAgo(record.createdAt)}{record.createdByName && ` by ${record.createdByName}`}{record.modifiedAt && ` · Changed ${timeAgo(record.modifiedAt)}`}{record.modifiedByName && ` by ${record.modifiedByName}`}</p>}
        </form>
      ) : (
        <History code={code} id={record!.id} form={form} lookups={lookups} />
      )}
    </Dialog>
  );
}

function History({ code, id, form, lookups }: { code: string; id: string; form: FormVersionDefinition; lookups: Map<string, Map<string, string>> }) {
  const history = useQuery({
    queryKey: ['record-history', code, id],
    queryFn: () => api.get<FormRecordChange[]>(`/forms/${code}/records/${id}/history`),
  });
  const fields = new Map(form.definition.fields.map((f) => [f.code, f]));
  const show = (c: string, v: unknown) => {
    const f = fields.get(c);
    return displayValue(f, v, f?.lookupList ? lookups.get(f.lookupList) : undefined) || '(empty)';
  };
  if (history.error) return <ErrorAlert error={history.error} />;
  if (!history.data) return <div className="empty">Loading history…</div>;
  return (
    <div className="history">
      {history.data.map((h, i) => {
        const keys = [...new Set([...Object.keys(h.oldData ?? {}), ...Object.keys(h.newData ?? {})])];
        const changed = keys.filter((k) => JSON.stringify(h.oldData?.[k]) !== JSON.stringify(h.newData?.[k]));
        return (
          <div key={i} className="history-item">
            <strong>{h.changeType}</strong> · {timeAgo(h.changedAt)}{h.changedByName && ` by ${h.changedByName}`} · form v{h.formVersionNo}
            {h.changeType.toLowerCase() === 'update' && changed.length > 0 && (
              <ul>
                {changed.map((k) => <li key={k}>{fields.get(k)?.label ?? k}: {show(k, h.oldData?.[k])} → {show(k, h.newData?.[k])}</li>)}
              </ul>
            )}
          </div>
        );
      })}
    </div>
  );
}
