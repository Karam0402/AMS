import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { getTenantSettings, saveTenantSettings, type TenantSettings } from '../../api/platform';
import { Tabs, TabSteps } from '../../components/Tabs';
import { HistoryPanel } from '../../components/History';
import { ErrorAlert } from '../../components/ui';
import { SearchSelect } from '../../components/SearchSelect';
import { timeZoneOptions, useCurrencyOptions, useLanguageOptions } from '../../api/regional';
import { companyLogoKey, deleteCompanyLogo, getCompanyLogo, saveCompanyLogo } from '../../api/logo';
import { CompanyLogoField, type LogoDraft } from './CompanyLogoField';

const DATE_FORMATS = ['dd-MM-yyyy', 'dd/MM/yyyy', 'MM/dd/yyyy', 'yyyy-MM-dd', 'dd MMM yyyy'];
const SECTIONS = [
  { id: 'regional', label: 'Regional' },
  { id: 'sign-in', label: 'Passwords and sign-in' },
  { id: 'retention', label: 'Log retention' },
  { id: 'history', label: 'History' },
] as const;
type SectionId = (typeof SECTIONS)[number]['id'];

export function SettingsPage() {
  const languageOptions = useLanguageOptions();
  const queryClient = useQueryClient();
  const settings = useQuery({ queryKey: ['settings'], queryFn: getTenantSettings });
  const currencyItems = useCurrencyOptions(settings.data?.currencyCode);
  const [form, setForm] = useState<TenantSettings | null>(null);
  const [saved, setSaved] = useState(false);
  const [tab, setTab] = useState<SectionId>('regional');
  const logo = useQuery({ queryKey: companyLogoKey, queryFn: getCompanyLogo });
  // undefined = keep the saved logo, null = remove it, otherwise the file chosen to replace it.
  const [logoDraft, setLogoDraft] = useState<LogoDraft | null | undefined>(undefined);
  if (settings.data && !form) setForm(settings.data);
  const save = useMutation({
    mutationFn: async () => {
      if (logoDraft === null) queryClient.setQueryData(companyLogoKey, await deleteCompanyLogo());
      else if (logoDraft) queryClient.setQueryData(companyLogoKey, await saveCompanyLogo({ fileName: logoDraft.fileName, contentType: logoDraft.contentType, content: logoDraft.dataUrl }));
      setLogoDraft(undefined);
      return saveTenantSettings(form!);
    },
    onMutate: () => setSaved(false),
    onSuccess: (fresh) => {
      setSaved(true);
      setForm(fresh);
      queryClient.setQueryData(['settings'], fresh);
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
      </div>
      <ErrorAlert error={settings.error ?? save.error} />
      {saved && <div className="success" role="status">Settings saved.</div>}
      {form && (
        <>
          <Tabs label="Settings sections" tabs={SECTIONS.map((x) => ({ id: x.id, label: x.label }))} value={tab} onChange={setTab} />
          <section className="panel stack settings-panel">
            {tab === 'regional' && (
              <div className="af-body flush">
                <p className="help af-full">These are the organisation defaults. A user who has their own language, currency or time zone in the user master uses theirs instead.</p>
                <div className="field">
                  <span className="label">Language<span className="req">*</span></span>
                  <SearchSelect items={languageOptions} value={form.languageCode || 'en'} onChange={(v) => { setSaved(false); setForm({ ...form, languageCode: v }); }} />
                </div>
                <div className="field">
                  <span className="label">Currency<span className="req">*</span></span>
                  <SearchSelect items={currencyItems} value={form.currencyCode} onChange={(v) => { setSaved(false); setForm({ ...form, currencyCode: v }); }} />
                  <span className="help">New assets are priced in it, unless the user has a currency of their own.</span>
                </div>
                <div className="field">
                  <span className="label">Time zone<span className="req">*</span></span>
                  <SearchSelect items={timeZoneOptions(form.timeZone)} value={form.timeZone} onChange={(v) => { setSaved(false); setForm({ ...form, timeZone: v }); }} />
                  <span className="help">Used for the nightly log clean-up, SLA working hours, PDFs and emails.</span>
                </div>
                <label className="field">
                  <span className="label">Date format</span>
                  <select className="select" value={form.dateFormat} onChange={(e) => { setSaved(false); setForm({ ...form, dateFormat: e.target.value }); }}>{DATE_FORMATS.map((d) => <option key={d}>{d}</option>)}</select>
                </label>
                <CompanyLogoField current={logo.data?.dataUrl ?? null} draft={logoDraft} onChange={(d) => { setSaved(false); setLogoDraft(d); }} />
              </div>
            )}
            {tab === 'sign-in' && (
              <div className="af-body flush">
                {num('passwordMinLength', 'Minimum password length', 10, 128)}
                {num('passwordHistoryCount', 'Previous passwords that cannot be reused', 5, 24)}
                {num('maxFailedAttempts', 'Failed sign-ins before lockout', 3, 5)}
                {num('lockoutMinutes', 'Lockout minutes', 15, 1440)}
              </div>
            )}
            {tab === 'retention' && (
              <>
                <div className="af-body flush">
                  {num('apiLogRetentionDays', 'API, database and browser logs (days)', 7, 3650)}
                  {num('securityLogRetentionDays', 'Security events (days)', 90, 3650)}
                  {num('auditRetentionDays', 'Business audit, who changed what (days)', 365, 36500, 'At least one year. The default, 2,555 days, is about 7 years.')}
                </div>
                <p className="help">Older rows are removed every night between 02:00 and 06:00 in your time zone.</p>
              </>
            )}
            {tab === 'history' && <HistoryPanel module="Platform" entityType="TenantSetting" />}
          </section>
          <div className="af-foot">
            <TabSteps tabs={SECTIONS} value={tab} onChange={setTab} />
            <span className="spacer" />
            <button type="button" className="btn primary" disabled={save.isPending} onClick={() => save.mutate()}>Save settings</button>
          </div>
        </>
      )}
    </>
  );
}
