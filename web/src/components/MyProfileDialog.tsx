import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../api/client';
import { SCREENS, useCurrencyOptions, useLanguageName, useLanguageOptions } from '../api/regional';
import { useAuth } from '../auth/AuthContext';
import { setDeviceLanguage, useT } from '../i18n';
import { MasterSelect, SearchSelect } from './SearchSelect';
import { Dialog, ErrorAlert } from './ui';

/** My Profile as saved: language and currency null mean "the organisation's". */
interface MyProfile {
  userName: string;
  displayName: string;
  email?: string | null;
  phone?: string | null;
  languageCode?: string | null;
  currencyCode?: string | null;
  locationCode?: string | null;
  defaultScreen?: string | null;
  organizationLanguageCode?: string | null;
  organizationCurrencyCode?: string | null;
  rowVersion: string;
}

type Form = { displayName: string; email: string; phone: string; languageCode: string; currencyCode: string; locationCode: string; defaultScreen: string };

/**
 * My Profile (profile menu): the signed-in user edits their own name, email, contact number, language, currency,
 * primary location and default screen. It needs no Users permission and never opens the Users admin screen.
 */
export function MyProfileDialog({ onClose }: { onClose: () => void }) {
  const t = useT();
  const queryClient = useQueryClient();
  const { can, reloadPermissions } = useAuth();
  const profile = useQuery({ queryKey: ['me', 'profile'], queryFn: () => api.get<MyProfile>('/me/profile'), staleTime: 0 });
  const p = profile.data;
  const [form, setForm] = useState<Form | null>(null);
  if (p && !form) {
    setForm({
      displayName: p.displayName, email: p.email ?? '', phone: p.phone ?? '', languageCode: p.languageCode ?? '',
      currencyCode: p.currencyCode ?? '', locationCode: p.locationCode ?? '', defaultScreen: p.defaultScreen ?? '',
    });
  }
  const languageOptions = useLanguageOptions(form?.languageCode);
  const currencyItems = useCurrencyOptions(form?.currencyCode);
  const languageName = useLanguageName();
  const screens = SCREENS.filter((s) => !s.permission || can(s.permission));
  const set = (patch: Partial<Form>) => setForm((f) => (f ? { ...f, ...patch } : f));
  const orgDefault = (v?: string | null) => (v ? t('profile.orgDefault', 'Organisation default ({{value}})', { value: v }) : t('profile.orgDefaultNone', 'Organisation default'));

  const save = useMutation({
    mutationFn: (f: Form) => api.put<MyProfile>('/me/profile', {
      displayName: f.displayName.trim(), email: f.email.trim() || null, phone: f.phone.trim() || null,
      languageCode: f.languageCode || null, currencyCode: f.currencyCode || null, locationCode: f.locationCode || null,
      defaultScreen: f.defaultScreen || null, rowVersion: p?.rowVersion ?? null,
    }),
    onSuccess: async (_, f) => {
      setDeviceLanguage(f.languageCode || p?.organizationLanguageCode || 'en');
      await reloadPermissions();
      await queryClient.invalidateQueries({ queryKey: ['me', 'profile'] });
      onClose();
    },
  });

  const valid = !!form && form.displayName.trim().length > 0;
  return (
    <Dialog title={t('profile.title', 'My Profile')} variant="wide" onClose={onClose}
      footer={<>
        <button type="button" className="btn" onClick={onClose}>{t('common.cancel', 'Cancel')}</button>
        <button type="button" className="btn primary" disabled={!valid || save.isPending} onClick={() => form && save.mutate(form)}>
          {save.isPending ? t('common.saving', 'Saving…') : t('common.save', 'Save')}
        </button>
      </>}>
      <ErrorAlert error={profile.error ?? save.error} />
      {!form ? (
        <p className="help">{t('common.loading', 'Loading')}…</p>
      ) : (
        <div className="row2">
          <label className="field">
            <span className="label">{t('profile.fullName', 'Full name')}<span className="req">*</span></span>
            <input className="input" value={form.displayName} maxLength={200} autoComplete="name" onChange={(e) => set({ displayName: e.target.value })} />
          </label>
          <label className="field">
            <span className="label">{t('profile.userName', 'User name')}</span>
            <input className="input" value={p?.userName ?? ''} disabled />
            <span className="help">{t('profile.userNameHelp', 'You sign in with it. An administrator can change it.')}</span>
          </label>
          <label className="field">
            <span className="label">{t('profile.email', 'Email address')}</span>
            <input className="input" type="email" value={form.email} maxLength={256} autoComplete="email" onChange={(e) => set({ email: e.target.value })} />
          </label>
          <label className="field">
            <span className="label">{t('profile.phone', 'Contact number')}</span>
            <input className="input" type="tel" value={form.phone} maxLength={50} autoComplete="tel" onChange={(e) => set({ phone: e.target.value })} />
          </label>
          <div className="field">
            <span className="label">{t('profile.language', 'Language')}</span>
            <SearchSelect items={languageOptions} value={form.languageCode} onChange={(v) => set({ languageCode: v })}
              emptyLabel={orgDefault(languageName(p?.organizationLanguageCode))} placeholder={orgDefault(languageName(p?.organizationLanguageCode))} />
          </div>
          <div className="field">
            <span className="label">{t('profile.currency', 'Currency')}</span>
            <SearchSelect items={currencyItems} value={form.currencyCode} onChange={(v) => set({ currencyCode: v })}
              emptyLabel={orgDefault(p?.organizationCurrencyCode)} placeholder={orgDefault(p?.organizationCurrencyCode)} />
            <span className="help">{t('profile.currencyHelp', 'Amounts show its symbol. Assets you add are priced in it.')}</span>
          </div>
          <div className="field">
            <span className="label">{t('profile.location', 'Primary location')}</span>
            <MasterSelect master="locations" value={form.locationCode} onChange={(v) => set({ locationCode: v })} />
            <span className="help">{t('profile.locationHelp', 'Selected by default when you add an asset.')}</span>
          </div>
          <div className="field">
            <span className="label">{t('profile.defaultScreen', 'Default screen')}</span>
            <SearchSelect items={screens} value={form.defaultScreen} onChange={(v) => set({ defaultScreen: v })}
              emptyLabel={t('profile.usualHome', 'Usual home page')} placeholder={t('profile.usualHome', 'Usual home page')} />
            <span className="help">{t('profile.defaultScreenHelp', 'Opens when you sign in. Overrides the role and organisation settings.')}</span>
          </div>
        </div>
      )}
    </Dialog>
  );
}
