import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useParams } from 'react-router';
import { api } from '../../api/client';
import { PRIORITIES, PriorityChip, TICKET_STATUSES, label, minutesText, type TicketSettings } from '../../api/maintenance';
import { useAuth } from '../../auth/AuthContext';
import { ErrorAlert } from '../../components/ui';

/*
  Help desk › Desk Settings: SLA targets and Workflow, each its own menu item and page (/tickets/settings/sla and
  /tickets/settings/workflow) so each can be given to people separately.
*/
const PAGES = {
  sla: { title: 'SLA Targets', sub: 'How quickly each priority must get a first response and be resolved.' },
  workflow: { title: 'Workflow', sub: 'Which status changes are allowed, and who may make them.' },
} as const;

export function TicketSettingsPage() {
  const { kind } = useParams();
  const page = kind === 'workflow' ? 'workflow' : 'sla';
  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs"><Link to="/tickets">Help desk</Link> › Desk Settings</p>
          <h1 className="page-title">{PAGES[page].title}</h1>
          <p className="sub">{PAGES[page].sub}</p>
        </div>
      </div>
      {page === 'sla' ? <SlaTargets /> : <Workflow />}
    </>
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
