import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useParams } from 'react-router';
import { api } from '../../api/client';
import { PRIORITIES, PriorityChip, TICKET_STATUSES, label, minutesText, type SlaClock, type TicketSettings } from '../../api/maintenance';
import { getTenantSettings } from '../../api/platform';
import { HistoryPanel } from '../../components/History';
import { Tabs, TabSteps } from '../../components/Tabs';
import { useAuth } from '../../auth/AuthContext';
import { ErrorAlert } from '../../components/ui';

/*
  Help desk › Desk Settings: SLA targets and Workflow, each its own menu item and page (/tickets/settings/sla and
  /tickets/settings/workflow) so each can be given to people separately.
*/
const PAGES = {
  sla: { title: 'SLA Targets', sub: 'How quickly each priority must get a first response and be resolved, and which hours count.' },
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

const DAY_NAMES = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday'];
const SLA_TABS = [
  { id: 'targets', label: 'Targets' },
  { id: 'clock', label: 'Working time' },
  { id: 'holidays', label: 'Holidays' },
  { id: 'history', label: 'History' },
] as const;
type SlaTab = (typeof SLA_TABS)[number]['id'];
type Rows = Record<Priority, { response: string; resolution: string }>;

const toMinutes = (t: string) => { const [h, m] = t.split(':').map(Number); return (h ?? 0) * 60 + (m ?? 0); };
const pad = (n: number) => String(n).padStart(2, '0');
const isoDate = (d: Date) => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;

/** The same counting as the database (Ticket.fn_SlaAddMinutes), on local dates, for the example on the screen. */
export function addWorkingMinutes(clock: SlaClock, start: Date, minutes: number): Date {
  if (clock.mode !== 'Working' || !clock.days.some((d) => d.isWorking)) return new Date(start.getTime() + minutes * 60_000);
  const holidays = new Set(clock.holidays.map((h) => h.date));
  let at = new Date(start);
  let left = minutes;
  for (let guard = 0; guard < 3700; guard++) {
    const dow = ((at.getDay() + 6) % 7) + 1;
    const day = clock.days.find((d) => d.day === dow);
    const midnight = new Date(at.getFullYear(), at.getMonth(), at.getDate());
    if (day?.isWorking && !holidays.has(isoDate(at))) {
      const from = new Date(midnight.getTime() + toMinutes(day.startTime) * 60_000);
      const to = new Date(midnight.getTime() + toMinutes(day.endTime) * 60_000);
      if (at < from) at = from;
      if (at < to) {
        const avail = (to.getTime() - at.getTime()) / 60_000;
        if (left <= avail) return new Date(at.getTime() + left * 60_000);
        left -= avail;
      }
    }
    at = new Date(midnight.getFullYear(), midnight.getMonth(), midnight.getDate() + 1);
  }
  return at;
}

function SlaTargets() {
  const { can } = useAuth();
  const queryClient = useQueryClient();
  const settings = useSettings();
  const zone = useQuery({ queryKey: ['settings'], queryFn: getTenantSettings, retry: false, staleTime: 300_000 });
  const [tab, setTab] = useState<SlaTab>('targets');
  const [rows, setRows] = useState<Rows | null>(null);
  const [clock, setClock] = useState<SlaClock | null>(null);
  const [saved, setSaved] = useState(false);
  const [holiday, setHoliday] = useState({ date: '', name: '' });
  if (!rows && settings.data) {
    const sla = settings.data.sla;
    const row = (p: Priority) => { const s = sla.find((x) => x.priority === p); return { response: String(s?.responseMinutes ?? ''), resolution: String(s?.resolutionMinutes ?? '') }; };
    setRows({ Critical: row('Critical'), High: row('High'), Medium: row('Medium'), Low: row('Low') });
    setClock(settings.data.clock);
  }
  const save = useMutation({
    mutationFn: () => api.put('/tickets/settings', {
      sla: PRIORITIES.map((p) => ({ priority: p, responseMinutes: Number(rows![p].response), resolutionMinutes: Number(rows![p].resolution) })),
      workflow: null,
      clock,
    }),
    onMutate: () => setSaved(false),
    onSuccess: async () => { await queryClient.invalidateQueries({ queryKey: ['ticket-settings'] }); setRows(null); setClock(null); setSaved(true); },
  });
  const manage = can('Ticket.Settings.Manage');
  const edit = (c: Partial<SlaClock>) => { setSaved(false); setClock({ ...clock!, ...c }); };
  const setDay = (day: number, change: Partial<SlaClock['days'][number]>) => edit({ days: clock!.days.map((d) => (d.day === day ? { ...d, ...change } : d)) });
  const working = clock?.mode === 'Working';
  const badHours = !!clock?.days.some((d) => d.isWorking && toMinutes(d.endTime) <= toMinutes(d.startTime));
  const noDays = working && !clock?.days.some((d) => d.isWorking);
  const holidayTaken = !!clock?.holidays.some((h) => h.date === holiday.date);

  // A worked example from the High resolution target: raised next Friday at 16:30.
  const example = (() => {
    if (!clock || !rows) return null;
    const minutes = Number(rows.High.resolution);
    if (!minutes) return null;
    const now = new Date();
    const friday = new Date(now.getFullYear(), now.getMonth(), now.getDate() + ((5 - now.getDay() + 7) % 7 || 7), 16, 30);
    const due = addWorkingMinutes(clock, friday, minutes);
    const fmt = (d: Date) => d.toLocaleString(undefined, { weekday: 'long', day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' });
    return `A High ticket (${minutesText(minutes)} to resolve) raised ${fmt(friday)} is due ${fmt(due)}.`;
  })();

  return (
    <>
      <Tabs numbered label="SLA sections" value={tab} onChange={setTab}
        tabs={SLA_TABS.map((t) => ({ id: t.id, label: t.label, flagged: t.id === 'clock' ? badHours || noDays : false }))} />
      <section className="panel stack sla-panel">
        <ErrorAlert error={settings.error ?? save.error} />
        {saved && <div className="success" role="status">SLA settings saved.</div>}
        {tab === 'targets' && rows && (
          <>
            <p className="help">Targets are in minutes, counted from when the ticket is raised on the SLA clock ({working ? 'working days and hours only' : '24 hours, 7 days'}; change it under Working time). Time on hold does not count.</p>
            <table className="t">
              <thead><tr><th>Priority</th><th>First response (minutes)</th><th>Resolution (minutes)</th><th /></tr></thead>
              <tbody>
                {PRIORITIES.map((p) => (
                  <tr key={p}>
                    <td><PriorityChip priority={p} /></td>
                    <td><input className="input" type="number" min={1} value={rows[p].response} disabled={!manage} aria-label={`${p} response minutes`} onChange={(e) => { setSaved(false); setRows({ ...rows, [p]: { ...rows[p], response: e.target.value } }); }} /><div className="help">{minutesText(Number(rows[p].response))}{working && ' of working time'}</div></td>
                    <td><input className="input" type="number" min={1} value={rows[p].resolution} disabled={!manage} aria-label={`${p} resolution minutes`} onChange={(e) => { setSaved(false); setRows({ ...rows, [p]: { ...rows[p], resolution: e.target.value } }); }} /><div className="help">{minutesText(Number(rows[p].resolution))}{working && ' of working time'}</div></td>
                    <td className="help">{settings.data?.sla.find((s) => s.priority === p)?.isDefault ? 'Built-in default' : 'Custom'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </>
        )}
        {tab === 'clock' && clock && (
          <>
            <p className="help">Choose when the SLA clock runs. Time outside working hours does not count, like time on hold.</p>
            <div className="sla-modes" role="radiogroup" aria-label="SLA clock">
              {([['24x7', '24 × 7', 'Every minute counts, all days.'], ['Working', 'Working days and hours', 'Only the days and hours switched on below.']] as const).map(([mode, title, help]) => (
                <label key={mode} className={clock.mode === mode ? 'sla-mode on' : 'sla-mode'}>
                  <input type="radio" name="sla-mode" checked={clock.mode === mode} disabled={!manage} onChange={() => edit({ mode })} />
                  <span><strong>{title}</strong><span className="help">{help}</span></span>
                </label>
              ))}
            </div>
            <table className={working ? 't sla-days' : 't sla-days sla-off'}>
              <thead><tr><th>Day</th><th>Working</th><th>From</th><th>To</th><th /></tr></thead>
              <tbody>
                {clock.days.map((d) => {
                  const bad = d.isWorking && toMinutes(d.endTime) <= toMinutes(d.startTime);
                  return (
                    <tr key={d.day} className={d.isWorking ? undefined : 'muted-row'}>
                      <td>{DAY_NAMES[d.day - 1]}</td>
                      <td><label className="switch"><input type="checkbox" role="switch" checked={d.isWorking} disabled={!manage || !working} aria-label={`${DAY_NAMES[d.day - 1]} is a working day`} onChange={(e) => setDay(d.day, { isWorking: e.target.checked })} /><span /></label></td>
                      <td>{d.isWorking ? <input className="input sla-time" type="time" value={d.startTime} disabled={!manage || !working} aria-label={`${DAY_NAMES[d.day - 1]} from`} onChange={(e) => setDay(d.day, { startTime: e.target.value })} /> : '—'}</td>
                      <td>{d.isWorking ? <input className="input sla-time" type="time" value={d.endTime} aria-invalid={bad} disabled={!manage || !working} aria-label={`${DAY_NAMES[d.day - 1]} to`} onChange={(e) => setDay(d.day, { endTime: e.target.value })} /> : '—'}</td>
                      <td className="help">{!d.isWorking ? 'Off' : bad ? <span className="error-text">Ends before it starts</span> : minutesText(toMinutes(d.endTime) - toMinutes(d.startTime))}</td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
            {noDays && <p className="error-text">Switch on at least one working day, or use the 24 × 7 clock.</p>}
            {working && example && !badHours && !noDays && <div className="sla-example"><strong>Example:</strong> {example}</div>}
            <p className="help">Times are in the company time zone from Organisation settings{zone.data ? ` (${zone.data.timeZone})` : ''}.</p>
          </>
        )}
        {tab === 'holidays' && clock && (
          <>
            <p className="help">Whole days when the SLA clock stops, such as public holidays. They count only when the clock is set to working days and hours.</p>
            <table className="t">
              <thead><tr><th>Date</th><th>Name</th><th><span className="sr-only">Actions</span></th></tr></thead>
              <tbody>
                {clock.holidays.map((h) => (
                  <tr key={h.date}>
                    <td>{new Date(`${h.date}T00:00`).toLocaleDateString(undefined, { weekday: 'short', day: 'numeric', month: 'short', year: 'numeric' })}</td>
                    <td>{h.name}</td>
                    <td className="row-actions">{manage && <button type="button" className="btn tiny" onClick={() => edit({ holidays: clock.holidays.filter((x) => x.date !== h.date) })}>Remove</button>}</td>
                  </tr>
                ))}
              </tbody>
            </table>
            {clock.holidays.length === 0 && <div className="empty">No holidays yet.</div>}
            {manage && (
              <div className="sla-add">
                <label className="field"><span className="label">Date</span><input className="input" type="date" value={holiday.date} aria-invalid={holidayTaken} onChange={(e) => setHoliday({ ...holiday, date: e.target.value })} /></label>
                <label className="field"><span className="label">Name</span><input className="input" maxLength={100} placeholder="For example: Diwali" value={holiday.name} onChange={(e) => setHoliday({ ...holiday, name: e.target.value })} /></label>
                <button type="button" className="btn" disabled={!holiday.date || !holiday.name.trim() || holidayTaken}
                  onClick={() => { edit({ holidays: [...clock.holidays, { date: holiday.date, name: holiday.name.trim() }].sort((a, b) => a.date.localeCompare(b.date)) }); setHoliday({ date: '', name: '' }); }}>+ Add holiday</button>
              </div>
            )}
            {holidayTaken && <p className="error-text">That date is already a holiday.</p>}
          </>
        )}
        {tab === 'history' && <HistoryPanel module="Ticket" entityType="Settings" entityId="Ticket" />}
      </section>
      <div className="af-foot">
        <TabSteps tabs={SLA_TABS} value={tab} onChange={setTab} />
        <span className="help">New targets and working time apply to tickets raised from now on, and to a ticket whose priority changes or that comes back from hold.</span>
        {manage && <button type="button" className="btn primary" disabled={save.isPending || !rows || badHours || noDays} onClick={() => save.mutate()}>Save SLA settings</button>}
      </div>
    </>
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
