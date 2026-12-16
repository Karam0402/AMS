import { useState, type FormEvent } from 'react';
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useNavigate } from 'react-router';
import { api } from '../api/client';
import type { FormSummary, FormVersionDefinition, PagedList } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { Dialog, ErrorAlert, Pager, SearchBox, timeAgo, useDebounced } from '../components/ui';
import { FORM_CODE_PATTERN } from '../forms/definition';

const PAGE_SIZE = 20;

export function FormsPage() {
  const { can } = useAuth();
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [creating, setCreating] = useState(false);
  const term = useDebounced(search.trim());

  const forms = useQuery({
    queryKey: ['forms', term, page],
    queryFn: () => api.get<PagedList<FormSummary>>(`/configuration/forms?search=${encodeURIComponent(term)}&page=${page}&pageSize=${PAGE_SIZE}`),
    placeholderData: keepPreviousData,
  });

  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">Configuration</p>
          <h1 className="page-title">Forms</h1>
          <p className="sub">Design the forms people fill in. Each publish creates a new version; older records keep working.</p>
        </div>
        {can('Configuration.Forms.Design') && (
          <div className="actions">
            <button type="button" className="btn primary" onClick={() => setCreating(true)}>New form</button>
          </div>
        )}
      </div>

      <div className="actions">
        <SearchBox busy={forms.isFetching} value={search} onChange={(v) => { setSearch(v); setPage(1); }} placeholder="Search by name or code" label="Search forms" />
      </div>

      <ErrorAlert error={forms.error} />

      <div className="table-wrap">
        <table className="t">
          <thead>
            <tr><th>Name</th><th>Code</th><th>Module</th><th>Status</th><th>Changed</th><th><span className="sr-only">Actions</span></th></tr>
          </thead>
          <tbody>
            {forms.data?.items.map((f) => (
              <tr key={f.code}>
                <td><Link to={`/forms/${f.code}`}><strong>{f.name}</strong></Link>{f.description && <div className="help">{f.description}</div>}</td>
                <td className="num">{f.code}</td>
                <td>{f.module}</td>
                <td>
                  <span className="actions" style={{ gap: 6 }}>
                    {f.publishedVersionNo ? <span className="chip published">Published v{f.publishedVersionNo}</span> : <span className="chip neutral">Not published</span>}
                    {f.hasDraft && <span className="chip draft">Draft</span>}
                  </span>
                </td>
                <td>{timeAgo(f.modifiedAt)}</td>
                <td style={{ textAlign: 'right' }}>
                  <span className="actions" style={{ justifyContent: 'flex-end', gap: 6 }}>
                    <Link className="btn small" to={`/forms/${f.code}`}>Design</Link>
                    {f.publishedVersionNo && <Link className="btn small" to={`/records/${f.code}`}>Records</Link>}
                  </span>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
        {forms.isLoading && <div className="empty">Loading forms…</div>}
        {forms.data && forms.data.items.length === 0 && (
          <div className="empty">{term ? 'No forms match your search.' : 'No forms yet. Choose New form to design the first one.'}</div>
        )}
        {forms.data && forms.data.total > 0 && <Pager busy={forms.isFetching} page={page} pageSize={PAGE_SIZE} total={forms.data.total} onPage={setPage} />}
      </div>

      {creating && <NewFormDialog onClose={() => setCreating(false)} />}
    </>
  );
}

function NewFormDialog({ onClose }: { onClose: () => void }) {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [name, setName] = useState('');
  const [code, setCode] = useState('');
  const [codeTouched, setCodeTouched] = useState(false);
  const [module, setModule] = useState('Asset');
  const [description, setDescription] = useState('');

  const suggested = name.toUpperCase().replace(/[^A-Z0-9]+/g, '_').replace(/^[^A-Z]+/, '').replace(/_+$/, '').slice(0, 30);
  const effectiveCode = codeTouched ? code : suggested;
  const codeOk = FORM_CODE_PATTERN.test(effectiveCode);

  const create = useMutation({
    mutationFn: () =>
      api.post<FormVersionDefinition>('/configuration/forms', {
        code: effectiveCode,
        name: name.trim(),
        module: module.trim() || null,
        description: description.trim() || null,
        definition: { sections: [{ code: 'General', title: 'General', columns: 2, sortOrder: 10 }], fields: [] },
      }),
    onSuccess: async (created) => {
      await queryClient.invalidateQueries({ queryKey: ['forms'] });
      navigate(`/forms/${created.formCode}`);
    },
  });

  function submit(e: FormEvent) {
    e.preventDefault();
    if (codeOk && name.trim()) create.mutate();
  }

  return (
    <Dialog
      title="New form"
      onClose={onClose}
      footer={
        <>
          <button type="button" className="btn" onClick={onClose}>Cancel</button>
          <button type="submit" form="new-form" className="btn primary" disabled={!codeOk || !name.trim() || create.isPending}>
            {create.isPending ? 'Creating…' : 'Create and design'}
          </button>
        </>
      }
    >
      <form id="new-form" onSubmit={submit} style={{ display: 'contents' }}>
        <ErrorAlert error={create.error} />
        <label className="field">
          <span className="label">Name</span>
          <input className="input" value={name} onChange={(e) => setName(e.target.value)} placeholder="Laptop" maxLength={200} required />
        </label>
        <label className="field">
          <span className="label">Code</span>
          <input
            className="input mono"
            value={effectiveCode}
            onChange={(e) => { setCodeTouched(true); setCode(e.target.value.toUpperCase()); }}
            aria-invalid={!!effectiveCode && !codeOk}
            maxLength={30}
            required
          />
          <span className={effectiveCode && !codeOk ? 'error-text' : 'help'}>
            2 to 30 capital letters, digits or underscores, starting with a letter. It can't change later.
          </span>
        </label>
        <label className="field">
          <span className="label">Module</span>
          <input className="input" value={module} onChange={(e) => setModule(e.target.value)} maxLength={50} />
        </label>
        <label className="field">
          <span className="label">Description</span>
          <textarea className="textarea" value={description} onChange={(e) => setDescription(e.target.value)} maxLength={1000} />
        </label>
      </form>
    </Dialog>
  );
}
