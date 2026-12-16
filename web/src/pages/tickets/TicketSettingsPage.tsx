import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link } from 'react-router';
import { api } from '../../api/client';
import { PRIORITIES, PriorityChip, TICKET_STATUSES, label, minutesText, type TicketCategory, type TicketSettings } from '../../api/maintenance';
import { useAuth } from '../../auth/AuthContext';
import { Tabs } from '../../components/Tabs';
import { UserPicker } from '../../components/UserPicker';
import { Dialog, ErrorAlert } from '../../components/ui';

export function TicketSettingsPage() {
  const [tab, setTab] = useState<'categories' | 'sla' | 'workflow'>('categories');
  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs"><Link to="/tickets">Tickets</Link></p>
          <h1 className="page-title">Desk settings</h1>
          <p className="sub">Categories and who handles them, response and resolution targets, and which status changes are allowed.</p>
        </div>
      </div>
      <Tabs tabs={[{ id: 'categories', label: 'Categories' }, { id: 'sla', label: 'SLA targets' }, { id: 'workflow', label: 'Workflow' }]} value={tab} onChange={setTab} label="Desk settings" />
      {tab === 'categories' && <Categories />}
      {tab === 'sla' && <SlaTargets />}
      {tab === 'workflow' && <Workflow />}
    </>
  );
}

function Categories() {
  const { can } = useAuth();
  const [open, setOpen] = useState<TicketCategory | 'new' | null>(null);
  const list = useQuery({ queryKey: ['ticket-categories', 'all'], queryFn: () => api.get<TicketCategory[]>('/tickets/categories?includeInactive=true') });
  return (
    <>
      <div className="toolbar" style={{ justifyContent: 'flex-end' }}>
        {can('Ticket.Settings.Manage') && <button type="button" className="btn primary" onClick={() => setOpen('new')}>Add category</button>}
      </div>
      <ErrorAlert error={list.error} />
      <div className="table-wrap">
        <table className="t clickable">
          <thead><tr><th>Category</th><th>Default priority</th><th>Assigned to</th><th>Escalates to</th><th>Tickets</th><th>Status</th></tr></thead>
          <tbody>
            {list.data?.map((c) => (
              <tr key={c.code} tabIndex={0} onClick={() => setOpen(c)} onKeyDown={(e) => e.key === 'Enter' && setOpen(c)}>
                <td><div>{c.name}</div><div className="num help">{c.code}</div></td>
                <td><PriorityChip priority={c.defaultPriority} /></td>
                <td>{c.defaultAssigneeDisplayName ?? <span className="help">Desk queue</span>}</td>
                <td>{c.escalationDisplayName ?? <span className="help">–</span>}</td>
                <td>{c.ticketCount}</td>
                <td>{c.isActive ? 'Active' : <span className="help">Inactive</span>}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {list.data?.length === 0 && <div className="empty">No categories yet. Add one so people can raise tickets.</div>}
      </div>
      {open && <CategoryDialog category={open === 'new' ? null : open} onClose={() => setOpen(null)} />}
    </>
  );
}

function CategoryDialog({ category, onClose }: { category: TicketCategory | null; onClose: () => void }) {
  const queryClient = useQueryClient();
  const [f, setF] = useState({
    code: category?.code ?? '', name: category?.name ?? '', defaultPriority: category?.defaultPriority ?? 'Medium',
    defaultAssigneeUserName: category?.defaultAssigneeUserName ?? '', escalationUserName: category?.escalationUserName ?? '',
    description: category?.description ?? '', isActive: category?.isActive ?? true,
  });
  const save = useMutation({
    mutationFn: () => api.put(`/tickets/categories/${encodeURIComponent(f.code.trim())}`, {
      name: f.name.trim(), defaultPriority: f.defaultPriority, defaultAssigneeUserName: f.defaultAssigneeUserName.trim() || null,
      escalationUserName: f.escalationUserName.trim() || null, description: f.description.trim() || null, isActive: f.isActive, rowVersion: category?.rowVersion ?? null,
    }),
    onSuccess: async () => { await queryClient.invalidateQueries({ queryKey: ['ticket-categories'] }); onClose(); },
  });
  return (
    <Dialog title={category ? `Category ${category.code}` : 'Add category'} onClose={onClose}
      footer={<><button type="button" className="btn" onClick={onClose}>Cancel</button><button type="button" className="btn primary" disabled={save.isPending || !f.code.trim() || !f.name.trim()} onClick={() => save.mutate()}>Save</button></>}>
      <ErrorAlert error={save.error} />
      <div className="row2">
        <label className="field"><span className="label">Code<span className="req">*</span></span><input className="input mono" value={f.code} disabled={!!category} maxLength={30} onChange={(e) => setF({ ...f, code: e.target.value.toUpperCase() })} /></label>
        <label className="field"><span className="label">Name<span className="req">*</span></span><input className="input" value={f.name} maxLength={100} onChange={(e) => setF({ ...f, name: e.target.value })} /></label>
      </div>
      <label className="field"><span className="label">Default priority</span><select className="select" value={f.defaultPriority} onChange={(e) => setF({ ...f, defaultPriority: e.target.value })}>{PRIORITIES.map((p) => <option key={p}>{p}</option>)}</select></label>
      <div className="row2">
        <UserPicker label="Assign new tickets to" value={f.defaultAssigneeUserName} onChange={(v) => setF({ ...f, defaultAssigneeUserName: v })} />
        <UserPicker label="Escalation contact" value={f.escalationUserName} onChange={(v) => setF({ ...f, escalationUserName: v })} />
      </div>
      <label className="field"><span className="label">Description</span><textarea className="textarea" value={f.description} maxLength={500} onChange={(e) => setF({ ...f, description: e.target.value })} /></label>
      <label className="check"><input type="checkbox" checked={f.isActive} onChange={(e) => setF({ ...f, isActive: e.target.checked })} /> Active (people can choose it when raising a ticket)</label>
    </Dialog>
  );
}

function useSettings() {
  return useQuery({ queryKey: ['ticket-settings'], queryFn: () => api.get<TicketSettings>('/tickets/settings') });
}

type Priority = (typeof PRIORITIES)[number];

function SlaTargets() {
  const { can } = useAuth();
  const queryClient = useQueryClient();
  const settings = useSettings();
  const [rows, setRows] = useState<Record<Priority, { response: string; resolution: string }> | null>(null);
  if (!rows && settings.data) {
    const sla = settings.data.sla;
    const row = (p: Priority) => { const s = sla.find((x) => x.priority === p); return { response: String(s?.responseMinutes ?? ''), resolution: String(s?.resolutionMinutes ?? '') }; };
    setRows({ Critical: row('Critical'), High: row('High'), Medium: row('Medium'), Low: row('Low') });
  }
  const save = useMutation({
    mutationFn: () => api.put('/tickets/settings', {
      sla: PRIORITIES.map((p) => ({ priority: p, responseMinutes: Number(rows![p].response), resolutionMinutes: Number(rows![p].resolution) })),
      workflow: null,
    }),
    onSuccess: async () => { await queryClient.invalidateQueries({ queryKey: ['ticket-settings'] }); setRows(null); },
  });
  const manage = can('Ticket.Settings.Manage');
  return (
    <section className="panel stack">
      <p className="help">Targets are in minutes on a 24-hour, 7-day clock, counted from when the ticket is raised. Time on hold does not count.</p>
      <ErrorAlert error={settings.error ?? save.error} />
      {rows && (
        <table className="t">
          <thead><tr><th>Priority</th><th>First response (minutes)</th><th>Resolution (minutes)</th><th /></tr></thead>
          <tbody>
            {PRIORITIES.map((p) => (
              <tr key={p}>
                <td><PriorityChip priority={p} /></td>
                <td><input className="input" type="number" min={1} value={rows[p].response} disabled={!manage} aria-label={`${p} response minutes`} onChange={(e) => setRows({ ...rows, [p]: { ...rows[p], response: e.target.value } })} /><div className="help">{minutesText(Number(rows[p].response))}</div></td>
                <td><input className="input" type="number" min={1} value={rows[p].resolution} disabled={!manage} aria-label={`${p} resolution minutes`} onChange={(e) => setRows({ ...rows, [p]: { ...rows[p], resolution: e.target.value } })} /><div className="help">{minutesText(Number(rows[p].resolution))}</div></td>
                <td className="help">{settings.data?.sla.find((s) => s.priority === p)?.isDefault ? 'Built-in default' : 'Custom'}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {manage && <div><button type="button" className="btn primary" disabled={save.isPending || !rows} onClick={() => save.mutate()}>Save targets</button></div>}
      <p className="help">New targets apply to tickets raised from now on, and to a ticket whose priority is changed.</p>
    </section>
  );
}

function Workflow() {
  const { can } = useAuth();
  const queryClient = useQueryClient();
  const settings = useSettings();
  const [steps, setSteps] = useState<Set<string> | null>(null);
  if (!steps && settings.data) setSteps(new Set(settings.data.workflow.map((w) => `${w.fromStatus}>${w.toStatus}`)));
  const save = useMutation({
    mutationFn: (reset: boolean) => api.put('/tickets/settings', {
      sla: null,
      workflow: reset ? [] : [...steps!].map((s) => { const [from, to] = s.split('>'); return { from, to }; }),
    }),
    onSuccess: async () => { await queryClient.invalidateQueries({ queryKey: ['ticket-settings'] }); setSteps(null); },
  });
  const manage = can('Ticket.Settings.Manage');
  const targets = TICKET_STATUSES.filter((s) => s !== 'New');
  const toggle = (k: string) => { const n = new Set(steps); if (n.has(k)) n.delete(k); else n.add(k); setSteps(n); };
  return (
    <section className="panel stack">
      <p className="help">
        Tick the status changes your team may make. Some rules always apply: a ticket is closed only from Resolved, resolving needs a description of the fix,
        and starting work needs an assignee. {settings.data && (settings.data.isCustomWorkflow ? 'This organisation uses its own workflow.' : 'This organisation uses the built-in workflow.')}
      </p>
      <ErrorAlert error={settings.error ?? save.error} />
      {steps && (
        <div className="table-wrap">
          <table className="matrix">
            <thead><tr><th>From \ To</th>{targets.map((s) => <th key={s}>{label(s)}</th>)}</tr></thead>
            <tbody>
              {TICKET_STATUSES.map((from) => (
                <tr key={from}>
                  <th>{label(from)}</th>
                  {targets.map((to) => {
                    const k = `${from}>${to}`;
                    const fixed = from === to || (to === 'Closed' && from !== 'Resolved');
                    return <td key={to}>{fixed ? '' : <input type="checkbox" aria-label={`${label(from)} to ${label(to)}`} checked={steps.has(k)} disabled={!manage} onChange={() => toggle(k)} />}</td>;
                  })}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {manage && (
        <div className="toolbar">
          <button type="button" className="btn primary" disabled={save.isPending || !steps} onClick={() => save.mutate(false)}>Save workflow</button>
          {settings.data?.isCustomWorkflow && <button type="button" className="btn" disabled={save.isPending} onClick={() => save.mutate(true)}>Restore built-in workflow</button>}
        </div>
      )}
    </section>
  );
}
