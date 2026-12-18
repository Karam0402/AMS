import { useEffect, useState, type FormEvent } from 'react';
import { useAuth } from '../auth/AuthContext';
import { ErrorAlert } from '../components/ui';
import { deviceLanguage, loadLanguages, setDeviceLanguage, switchLanguage, useT, type Language } from '../i18n';

const LAST_TENANT = 'ams.lastTenant';

/** Before sign-in: the language of this device (after sign-in the user's own, or the organisation's, takes over). */
function LoginLanguage() {
  const t = useT();
  const [list, setList] = useState<Language[]>([]);
  const [value, setValue] = useState(deviceLanguage);
  useEffect(() => { void loadLanguages().then(setList); }, []);
  if (list.length < 2) return null;
  return (
    <div className="login-lang">
      <label className="lang-select">
        <span className="sr-only">{t('login.language', 'Language')}</span>
        <select value={value} aria-label={t('login.language', 'Language')} onChange={(e) => {
          setValue(e.target.value);
          setDeviceLanguage(e.target.value);
          void switchLanguage(e.target.value, 'public');
        }}>
          {list.map((l) => <option key={l.code} value={l.code}>{l.nativeName}</option>)}
        </select>
      </label>
    </div>
  );
}

export function LoginPage() {
  const t = useT();
  const { login } = useAuth();
  const [tenantCode, setTenantCode] = useState(() => localStorage.getItem(LAST_TENANT) ?? '');
  const [userName, setUserName] = useState('');
  const [password, setPassword] = useState('');
  const [error, setError] = useState<unknown>(null);
  const [busy, setBusy] = useState(false);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError(null);
    try {
      await login(tenantCode.trim(), userName.trim(), password);
      localStorage.setItem(LAST_TENANT, tenantCode.trim());
    } catch (err) {
      setError(err);
      setPassword('');
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="login-page">
      <form className="login-card" onSubmit={submit} aria-labelledby="login-title">
        <div className="login-brand">
          <img src="/brand/ams-logo.png" alt="AMS" width={207} height={48} />
        </div>
        <LoginLanguage />
        <h1 id="login-title">{t('login.title', 'Sign in')}</h1>
        <ErrorAlert error={error} />
        <label className="field">
          <span className="label">{t('login.organisation', 'Organisation code')}</span>
          <input className="input" value={tenantCode} onChange={(e) => setTenantCode(e.target.value)} autoComplete="organization" required autoFocus={!tenantCode} />
        </label>
        <label className="field">
          <span className="label">{t('login.userName', 'User name')}</span>
          <input className="input" value={userName} onChange={(e) => setUserName(e.target.value)} autoComplete="username" required autoFocus={!!tenantCode} />
        </label>
        <label className="field">
          <span className="label">{t('login.password', 'Password')}</span>
          <input className="input" type="password" value={password} onChange={(e) => setPassword(e.target.value)} autoComplete="current-password" required />
        </label>
        <button type="submit" className="btn primary" disabled={busy} style={{ justifyContent: 'center' }}>
          {busy ? t('login.signingIn', 'Signing in…') : t('login.signIn', 'Sign in')}
        </button>
      </form>
    </div>
  );
}
