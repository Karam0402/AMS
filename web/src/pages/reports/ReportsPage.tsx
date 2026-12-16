import { useMemo, useState } from 'react';
import { keepPreviousData, useMutation, useQuery } from '@tanstack/react-query';
import { useSearchParams } from 'react-router';
import { api, download } from '../../api/client';
import type { CategoryItem } from '../../api/asset';
import { qs } from '../../api/platform';
import { formatCell, isNumeric, resolveDate, type ReportData, type ReportInfo, type ReportParameter } from '../../api/reporting';
import { CodePicker } from '../../components/CodePicker';
import { ErrorAlert } from '../../components/ui';

const FORMATS = [
  { code: 'xlsx', label: 'Excel' },
  { code: 'pdf', label: 'PDF' },
  { code: 'csv', label: 'CSV' },
] as const;

/**
  The report catalog on the left, the chosen report on the right. Filters live in the URL, so a report with its filters can be
  bookmarked or sent to a colleague. The screen shows up to 500 rows; exports write the full result.
*/
export function ReportsPage() {
  const [params, setParams] = useSearchParams();
  const catalog = useQuery({ queryKey: ['reports'], queryFn: () => api.get<ReportInfo[]>('/reports') });
  const reports = catalog.data ?? [];
  const key = params.get('report') ?? reports[0]?.key ?? '';
  const report = reports.find((r) => r.key === key);
  const groups = useMemo(() => {
    const map = new Map<string, ReportInfo[]>();
    for (const r of reports) map.set(r.module, [...(map.get(r.module) ?? []), r]);
    return [...map.entries()];
  }, [reports]);

  const pick = (k: string) => setParams({ report: k });

  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">Reports</p>
          <h1 className="page-title">Reports</h1>
          <p className="sub">Run a report on screen, then download it as Excel, PDF or CSV with the same filters.</p>
        </div>
      </div>
      {catalog.error && <ErrorAlert error={catalog.error} />}
      {catalog.data && reports.length === 0 && <div className="empty">There are no reports you can run. Ask your administrator for read access to assets, maintenance, tickets or audits.</div>}
      {reports.length > 0 && (
        <div className="reports-layout">
          <nav className="panel report-nav" aria-label="Reports">
            {groups.map(([module, items]) => (
              <div key={module}>
                <p className="group">{module}</p>
                {items.map((r) => (
                  <button key={r.key} type="button" className={r.key === key ? 'report-link active' : 'report-link'} aria-current={r.key === key ? 'page' : undefined} onClick={() => pick(r.key)}>
                    {r.title}
                  </button>
                ))}
              </div>
            ))}
          </nav>
          {report ? <ReportView key={report.key} report={report} /> : <div className="empty">This report does not exist or you cannot run it.</div>}
        </div>
      )}
    </>
  );
}

function ReportView({ report }: { report: ReportInfo }) {
  const [params, setParams] = useSearchParams();
  const initial = () => Object.fromEntries(report.parameters.map((p) => [p.name, params.get(p.name) ?? (p.kind === 'Date' ? resolveDate(p.default) : p.default ?? '')]));
  const [draft, setDraft] = useState<Record<string, string>>(initial);
  const [applied, setApplied] = useState<Record<string, string>>(initial);
  const filters = Object.fromEntries(Object.entries(applied).filter(([, v]) => v !== ''));
  const run = useQuery({
    queryKey: ['report', report.key, filters],
    queryFn: () => api.get<ReportData>(`/reports/${encodeURIComponent(report.key)}${qs({ ...filters, limit: 500 })}`),
    placeholderData: keepPreviousData,
  });
  const exportFile = useMutation({
    mutationFn: (format: string) => download(`/reports/${encodeURIComponent(report.key)}/export${qs({ ...filters, format })}`, `${report.key}.${format}`),
  });

  const apply = (e: React.FormEvent) => {
    e.preventDefault();
    setApplied(draft);
    setParams({ report: report.key, ...Object.fromEntries(Object.entries(draft).filter(([, v]) => v !== '')) }, { replace: true });
  };
  const reset = () => {
    const d = Object.fromEntries(report.parameters.map((p) => [p.name, p.kind === 'Date' ? resolveDate(p.default) : p.default ?? '']));
    setDraft(d);
    setApplied(d);
    setParams({ report: report.key }, { replace: true });
  };

  const data = run.data;
  const rows = data?.rows ?? [];
  const totals = report.columns.some((c) => c.sum) && rows.length > 0
    ? report.columns.map((c) => (c.sum ? rows.reduce((s, r) => s + (Number(r[c.key]) || 0), 0) : null))
    : null;

  return (
    <div className="stack report-view">
      <section className="panel">
        <div className="chart-head">
          <div>
            <h2 className="panel-title">{report.title}</h2>
            <p className="help" style={{ margin: 0 }}>{report.description}</p>
          </div>
          <div className="toolbar" role="group" aria-label="Download">
            {FORMATS.map((f) => (
              <button key={f.code} type="button" className="btn small" disabled={exportFile.isPending} onClick={() => exportFile.mutate(f.code)}>{f.label}</button>
            ))}
          </div>
        </div>
        {report.parameters.length > 0 && (
          <form className="filters report-filters" onSubmit={apply}>
            {report.parameters.map((p) => <ParameterField key={p.name} p={p} value={draft[p.name] ?? ''} onChange={(v) => setDraft({ ...draft, [p.name]: v })} />)}
            <button type="submit" className="btn primary">Run report</button>
            <button type="button" className="btn" onClick={reset}>Reset</button>
          </form>
        )}
        {exportFile.error && <ErrorAlert error={exportFile.error} title="The download did not start" />}
      </section>

      {run.error && <ErrorAlert error={run.error} />}
      {data && (
        <section className="panel flush">
          <div className="report-meta">
            <span>{rows.length === 0 ? 'No rows match these filters.' : `${rows.length.toLocaleString()} row${rows.length === 1 ? '' : 's'}`}{run.isFetching ? ' · refreshing…' : ''}</span>
            {data.filters.length > 0 && <span className="help">{data.filters.join(' · ')}</span>}
          </div>
          {data.truncated && (
            <p className="report-note">The screen shows the first {data.limit.toLocaleString()} rows. Download the report for the full result.</p>
          )}
          {rows.length > 0 && (
            <div className="table-scroll">
              <table className="t report-table">
                <thead>
                  <tr>{report.columns.map((c) => <th key={c.key} className={isNumeric(c.kind) ? 'r' : undefined}>{c.header}</th>)}</tr>
                </thead>
                <tbody>
                  {rows.map((r, i) => (
                    <tr key={i}>{report.columns.map((c) => <td key={c.key} className={isNumeric(c.kind) ? 'r num' : undefined}>{formatCell(r[c.key], c.kind)}</td>)}</tr>
                  ))}
                </tbody>
                {totals && (
                  <tfoot>
                    <tr>{report.columns.map((c, i) => <td key={c.key} className={isNumeric(c.kind) ? 'r num' : undefined}>{i === 0 ? 'Total' : totals[i] != null ? formatCell(totals[i], c.kind) : ''}</td>)}</tr>
                  </tfoot>
                )}
              </table>
            </div>
          )}
        </section>
      )}
    </div>
  );
}

function ParameterField({ p, value, onChange }: { p: ReportParameter; value: string; onChange: (v: string) => void }) {
  const categories = useQuery({ queryKey: ['asset-categories'], queryFn: () => api.get<CategoryItem[]>('/asset/categories'), enabled: p.kind === 'Category' });
  switch (p.kind) {
    case 'Date':
      return <label className="field"><span>{p.label}</span><input className="input" type="date" value={value} onChange={(e) => onChange(e.target.value)} /></label>;
    case 'Location':
      return <div className="picker-field"><CodePicker master="locations" label={p.label} value={value} onChange={onChange} /></div>;
    case 'Department':
      return <div className="picker-field"><CodePicker master="departments" label={p.label} value={value} onChange={onChange} /></div>;
    case 'Category':
      return (
        <label className="field"><span>{p.label}</span>
          <select className="select" value={value} onChange={(e) => onChange(e.target.value)}>
            <option value="">All categories</option>
            {(categories.data ?? []).map((c) => <option key={c.code} value={c.code}>{'  '.repeat(c.depth)}{c.name}</option>)}
          </select>
        </label>
      );
    case 'Choice':
      return (
        <label className="field"><span>{p.label}</span>
          <select className="select" value={value} onChange={(e) => onChange(e.target.value)}>
            {!p.default && <option value="">Any</option>}
            {(p.options ?? []).map((o) => <option key={o} value={o}>{o.replace(/([a-z])([A-Z])/g, '$1 $2')}</option>)}
          </select>
        </label>
      );
    case 'Number':
      return <label className="field"><span>{p.label}</span><input className="input" type="number" min={0} value={value} onChange={(e) => onChange(e.target.value)} style={{ width: 120 }} /></label>;
    default:
      return <label className="field"><span>{p.label}</span><input className="input" value={value} onChange={(e) => onChange(e.target.value)} /></label>;
  }
}
