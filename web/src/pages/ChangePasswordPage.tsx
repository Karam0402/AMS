import { useAuth } from '../auth/AuthContext';
import { ChangePasswordForm } from '../components/AccountDialogs';

/** Shown instead of the app when the user signed in with a temporary password. */
export function ChangePasswordPage() {
  const { user, logout } = useAuth();
  return (
    <div className="login-page">
      <div className="login-card">
        <div className="brand" style={{ color: 'var(--ink)' }}>
          <span className="brand-mark" aria-hidden="true">A</span>
          <span className="brand-name">AMS</span>
        </div>
        <h1>Choose a new password</h1>
        <p className="note">Hello {user?.displayName}. You signed in with a temporary password. Choose your own password to continue.</p>
        <ChangePasswordForm onDone={() => undefined} submitLabel="Save and continue" />
        <button type="button" className="btn" onClick={() => void logout()}>Sign out</button>
      </div>
    </div>
  );
}
