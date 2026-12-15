import { useState, type FormEvent } from 'react';
import { useAuth } from '../auth/AuthContext';
import { ErrorAlert } from '../components/ui';

const LAST_TENANT = 'ams.lastTenant';

export function LoginPage() {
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
        <div className="brand" style={{ color: 'var(--ink)' }}>
          <span className="brand-mark" aria-hidden="true">A</span>
          <span className="brand-name">AMS</span>
        </div>
        <h1 id="login-title">Sign in</h1>
        <ErrorAlert error={error} />
        <label className="field">
          <span className="label">Organisation code</span>
          <input className="input" value={tenantCode} onChange={(e) => setTenantCode(e.target.value)} autoComplete="organization" required autoFocus={!tenantCode} />
        </label>
        <label className="field">
          <span className="label">User name</span>
          <input className="input" value={userName} onChange={(e) => setUserName(e.target.value)} autoComplete="username" required autoFocus={!!tenantCode} />
        </label>
        <label className="field">
          <span className="label">Password</span>
          <input className="input" type="password" value={password} onChange={(e) => setPassword(e.target.value)} autoComplete="current-password" required />
        </label>
        <button type="submit" className="btn primary" disabled={busy} style={{ justifyContent: 'center' }}>
          {busy ? 'Signing in…' : 'Sign in'}
        </button>
      </form>
    </div>
  );
}
