import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { api, onSessionEnd, refreshSession, signIn, signOut } from '../api/client';
import type { AuthenticatedUser, CurrentUser, WebSession } from '../api/types';

type Status = 'loading' | 'signedOut' | 'signedIn';

interface AuthState {
  status: Status;
  user: AuthenticatedUser | null;
  permissions: ReadonlySet<string>;
  roles: string[];
  /** Effective language, currency and time zone (the user's own, otherwise the organisation's), default screen and primary location. */
  preferences: { languageCode: string; currencyCode: string | null; timeZone: string | null; defaultScreen: string | null; locationCode: string | null };
  login: (tenantCode: string, userName: string, password: string) => Promise<void>;
  logout: () => Promise<void>;
  can: (permission: string) => boolean;
  reloadPermissions: () => Promise<void>;
  /** After a password change: get a fresh token without the change-password flag. */
  renewSession: () => Promise<void>;
}

const AuthContext = createContext<AuthState | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [status, setStatus] = useState<Status>('loading');
  const [user, setUser] = useState<AuthenticatedUser | null>(null);
  const [me, setMe] = useState<CurrentUser | null>(null);
  const timer = useRef<number | undefined>(undefined);
  const queryClient = useQueryClient();

  const endSession = useCallback(() => {
    window.clearTimeout(timer.current);
    queryClient.clear();
    setUser(null);
    setMe(null);
    setStatus('signedOut');
  }, [queryClient]);

  const loadMe = useCallback(async () => {
    const fresh = await api.get<CurrentUser>('/me');
    setMe(fresh);
    // My Profile can rename the user: keep the name in the top bar in step.
    setUser((u) => (u && fresh.profile.displayName && u.displayName !== fresh.profile.displayName ? { ...u, displayName: fresh.profile.displayName } : u));
    document.documentElement.lang = fresh.profile.languageCode ?? 'en';
  }, []);

  // Refresh a minute before the access token runs out, so pages never see an expired token.
  const startSession = useCallback(async (session: WebSession) => {
    setUser(session.user);
    await loadMe();
    setStatus('signedIn');
    window.clearTimeout(timer.current);
    const wait = Math.max(10_000, new Date(session.accessTokenExpiresAt).getTime() - Date.now() - 60_000);
    timer.current = window.setTimeout(async () => {
      const next = await refreshSession();
      if (next) await startSession(next);
      else endSession();
    }, wait);
  }, [endSession, loadMe]);

  useEffect(() => {
    onSessionEnd(endSession);
    let cancelled = false;
    refreshSession()
      .then(async (session) => {
        if (cancelled) return;
        if (session) await startSession(session);
        else setStatus('signedOut');
      })
      .catch(() => !cancelled && setStatus('signedOut'));
    return () => {
      cancelled = true;
      onSessionEnd(null);
      window.clearTimeout(timer.current);
    };
  }, [endSession, startSession]);

  const value = useMemo<AuthState>(() => {
    const permissions = new Set(me?.permissions ?? []);
    return {
      status,
      user,
      permissions,
      roles: (me?.profile.roles ?? []).map((r) => r.name),
      preferences: {
        languageCode: me?.profile.languageCode ?? 'en',
        currencyCode: me?.profile.currencyCode ?? null,
        timeZone: me?.profile.timeZone ?? null,
        defaultScreen: me?.profile.defaultScreen ?? null,
        locationCode: me?.profile.locationCode ?? null,
      },
      login: async (tenantCode, userName, password) => startSession(await signIn(tenantCode, userName, password)),
      logout: async () => {
        await signOut();
        endSession();
      },
      can: (permission) => permissions.has(permission),
      reloadPermissions: loadMe,
      renewSession: async () => {
        const next = await refreshSession();
        if (next) await startSession(next);
        else endSession();
      },
    };
  }, [status, user, me, startSession, endSession, loadMe]);

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth(): AuthState {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuth must be used inside AuthProvider');
  return ctx;
}
