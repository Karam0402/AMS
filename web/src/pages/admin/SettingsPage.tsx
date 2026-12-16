import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api/client';
import type { TenantSettings } from '../../api/platform';
import { HistoryPanel } from '../../components/History';
import { ErrorAlert } from '../../components/ui';

const DATE_FORMATS = ['dd-MM-yyyy', 'dd/MM/yyyy', 'MM/dd/yyyy', 'yyyy-MM-dd', 'dd MMM yyyy'];
const ZONES = ['India Standard Time', 'Asia/Kolkata', 'UTC', 'Asia/Dubai', 'Asia/Singapore', 'Europe/London', 'America/New_York'];

export function SettingsPage() {
  const queryClient = useQueryClient();
  const settings = useQuery({ queryKey: ['settings'], queryFn: () => api.get<TenantSettings>('/platform/settings') });
  const [form, setForm] = useState<TenantSettings | null>(null);
  const [saved, setSaved] = useState(false);
  if (settings.data && !form) setForm(settings.data);
  const save = useMutation({
    mutationFn: () => api.put('/platform/settings', form),
    onSuccess: async () => {
      setSaved(true);
      setForm(null);
      await queryClient.invalidateQueries({ queryKey: ['settings'] });
    },
  });
  const num = (key: keyof TenantSettings, label: string, min: number, max: number, help?: string) => form && (
    <label className="field">
      <span className="label">{label}</span>
      <input className="input" type="number" min={min} max={max} value={form[key] as number} onChange={(e) => { setSaved(false); setForm({ ...form, [key]: Number(e.target.value) }); }} />
      <span className="help">{help ?? `Between ${min} and ${max}.`}</span>
    </label>
  );

  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">Administration</p>
          <h1 className="page-title">Organisation settings</h1>
          <p className="sub">Regional formats, password and lockout rules, and how long logs are kept.</p>
        </div>
        <div className="actions"><button type="button" className="btn primary" disabled={!form || save.isPending} onClick={() => save.mutate()}>Save settings</button></div>
      </div>
      <ErrorAlert error={settings.error ?? save.error} />
      {saved && <div className="success" role="status">Settings saved.</div>}
      {form && (
        <div className="cards-2">
          <section className="panel stack">
            <h2 className="panel-title">Regional</h2>
            <label className="field">
              <span className="label">Time zone</span>
              <input className="input" list="zones" value={form.timeZone} onChange={(e) => setForm({ ...form, timeZone: e.target.value })} />
              <datalist id="zones">{ZONES.map((z) => <option key={z} value={z} />)}</datalist>
              <span className="help">Windows or IANA name. Used for the nightly log clean-up and for dates on reports.</span>
            </label>
            <label className="field">
              <span className="label">Date format</span>
              <select className="select" value={form.dateFormat} onChange={(e) => setForm({ ...form, dateFormat: e.target.value })}>{DATE_FORMATS.map((d) => <option key={d}>{d}</option>)}</select>
            </label>
            <label className="field"><span className="label">Currency</span><input className="input mono" maxLength={3} value={form.currencyCode} onChange={(e) => setForm({ ...form, currencyCode: e.target.value.toUpperCase() })} /></label>
          </section>
          <section className="panel stack">
            <h2 className="panel-title">Passwords and sign-in</h2>
            {num('passwordMinLength', 'Minimum password length', 10, 128)}
            {num('passwordHistoryCount', 'Previous passwords that cannot be reused', 5, 24)}
            {num('maxFailedAttempts', 'Failed sign-ins before lockout', 3, 5)}
            {num('lockoutMinutes', 'Lockout minutes', 15, 1440)}
          </section>
          <section className="panel stack">
            <h2 className="panel-title">Log retention (days)</h2>
            {num('apiLogRetentionDays', 'API, database and browser logs', 7, 3650)}
            {num('securityLogRetentionDays', 'Security events', 90, 3650)}
            {num('auditRetentionDays', 'Business audit (who changed what)', 365, 36500, 'At least one year. The default, 2,555 days, is about 7 years.')}
            <p className="help">Older rows are removed every night between 02:00 and 06:00 in your time zone.</p>
          </section>
          <section className="panel stack">
            <h2 className="panel-title">History</h2>
            <HistoryPanel module="Platform" entityType="TenantSetting" />
          </section>
        </div>
      )}
    </>
  );
}
