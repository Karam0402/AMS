import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../api/client';
import { localTime, type SessionInfo } from '../api/platform';
import { useAuth } from '../auth/AuthContext';
import { Dialog, ErrorAlert } from './ui';

/** Change-password form, used from the user menu and on the forced change page. */
export function ChangePasswordForm({ onDone, submitLabel = 'Change password' }: { onDone: () => void; submitLabel?: string }) {
  const { renewSession } = useAuth();
  const [current, setCurrent] = useState('');
  const [next, setNext] = useState('');
  const [repeat, setRepeat] = useState('');
  const change = useMutation({
    mutationFn: () => api.post('/me/password', { currentPassword: current, newPassword: next }),
    onSuccess: async () => {
      await renewSession();
      onDone();
    },
  });
  const mismatch = repeat.length > 0 && repeat !== next;

  function submit(e: FormEvent) {
    e.preventDefault();
    if (mismatch) return;
    change.mutate();
  }

  return (
    <form onSubmit={submit} style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
      <ErrorAlert error={change.error} />
      <label className="field">
        <span className="label">Current password</span>
        <input className="input" type="password" autoComplete="current-password" value={current} onChange={(e) => setCurrent(e.target.value)} required />
      </label>
      <label className="field">
        <span className="label">New password</span>
        <input className="input" type="password" autoComplete="new-password" value={next} onChange={(e) => setNext(e.target.value)} required minLength={10} />
        <span className="help">At least 10 characters. Avoid common passwords and your user name. Long phrases work well.</span>
      </label>
      <label className="field">
        <span className="label">Repeat new password</span>
        <input className="input" type="password" autoComplete="new-password" value={repeat} onChange={(e) => setRepeat(e.target.value)} required aria-invalid={mismatch} />
        {mismatch && <span className="error-text">The two new passwords are different.</span>}
      </label>
      <button type="submit" className="btn primary" disabled={change.isPending || mismatch}>{change.isPending ? 'Saving…' : submitLabel}</button>
    </form>
  );
}

export function ChangePasswordDialog({ onClose }: { onClose: () => void }) {
  const [done, setDone] = useState(false);
  return (
    <Dialog title="Change password" onClose={onClose}>
      {done ? (
        <div className="success">Your password has been changed. Your other sessions were signed out.</div>
      ) : (
        <ChangePasswordForm onDone={() => setDone(true)} />
      )}
    </Dialog>
  );
}

function browserName(agent: string | null | undefined): string {
  if (!agent) return 'Unknown device';
  const browser = /Edg\//.test(agent) ? 'Edge' : /Chrome\//.test(agent) ? 'Chrome' : /Firefox\//.test(agent) ? 'Firefox' : /Safari\//.test(agent) ? 'Safari' : 'Browser';
  const os = /Windows/.test(agent) ? 'Windows' : /Android/.test(agent) ? 'Android' : /iPhone|iPad/.test(agent) ? 'iOS' : /Mac OS/.test(agent) ? 'macOS' : /Linux/.test(agent) ? 'Linux' : '';
  return os ? `${browser} on ${os}` : browser;
}

/** Sessions list: yours (from the user menu) or another user's (from the Users screen). */
export function SessionsList({ path, canRevoke = true }: { path: string; canRevoke?: boolean }) {
  const queryClient = useQueryClient();
  const sessions = useQuery({ queryKey: ['sessions', path], queryFn: () => api.get<SessionInfo[]>(path) });
  const revoke = useMutation({
    mutationFn: (id: string) => api.delete(`/me/sessions/${id}`),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['sessions', path] }),
  });
  return (
    <>
      <ErrorAlert error={sessions.error ?? revoke.error} />
      {sessions.data?.length === 0 && <p className="help">No active sessions.</p>}
      <div className="table-wrap">
        <table className="t">
          <thead><tr><th>Device</th><th>Signed in</th><th>Last used</th><th>IP address</th>{canRevoke && <th aria-label="Actions" />}</tr></thead>
          <tbody>
            {sessions.data?.map((s) => (
              <tr key={s.sessionId}>
                <td>{browserName(s.userAgent)} {s.isCurrent && <span className="chip published">This session</span>}</td>
                <td>{localTime(s.startedAt)}</td>
                <td>{localTime(s.lastUsedAt)}</td>
                <td className="num">{s.clientIp}</td>
                {canRevoke && <td>{!s.isCurrent && <button type="button" className="btn small" disabled={revoke.isPending} onClick={() => revoke.mutate(s.sessionId)}>Sign out</button>}</td>}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </>
  );
}

export function MySessionsDialog({ onClose }: { onClose: () => void }) {
  return (
    <Dialog title="Where you are signed in" onClose={onClose} variant="wide">
      <SessionsList path="/me/sessions" />
    </Dialog>
  );
}
