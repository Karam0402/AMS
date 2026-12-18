import type { ApiEnvelope, ApiErrorItem, WebSession } from './types';

/** An API call that failed: carries the server's error list and correlation id for support. */
export class ApiError extends Error {
  readonly status: number;
  readonly errors: ApiErrorItem[];
  readonly correlationId?: string;

  constructor(status: number, errors: ApiErrorItem[], correlationId?: string) {
    super(errors[0]?.message ?? `Request failed (${status}).`);
    this.name = 'ApiError';
    this.status = status;
    this.errors = errors;
    this.correlationId = correlationId;
  }

  get code(): string | undefined {
    return this.errors[0]?.code;
  }

  /** Errors for one field, matched on the server's field name (case-insensitive). */
  forField(field: string): ApiErrorItem[] {
    const f = field.toLowerCase();
    return this.errors.filter((e) => e.field?.toLowerCase() === f);
  }
}

const base = '/api/v1';

// The access token lives in memory only. The refresh token is an HttpOnly cookie the script never sees.
let accessToken: string | null = null;
let refreshing: Promise<WebSession | null> | null = null;
let onSessionEnded: (() => void) | null = null;

export function setAccessToken(token: string | null) {
  accessToken = token;
}

export function onSessionEnd(handler: (() => void) | null) {
  onSessionEnded = handler;
}

function newCorrelationId(): string {
  return crypto.randomUUID().replaceAll('-', '');
}

async function readEnvelope<T>(response: Response): Promise<ApiEnvelope<T> | null> {
  const type = response.headers.get('content-type') ?? '';
  if (!type.includes('json')) return null;
  try {
    return (await response.json()) as ApiEnvelope<T>;
  } catch {
    return null;
  }
}

async function send<T>(method: string, path: string, body?: unknown, retry = true): Promise<ApiEnvelope<T>> {
  const headers: Record<string, string> = {
    Accept: 'application/json',
    'X-Correlation-Id': newCorrelationId(),
  };
  if (body !== undefined) headers['Content-Type'] = 'application/json';
  if (accessToken) headers.Authorization = `Bearer ${accessToken}`;

  let response: Response;
  try {
    response = await fetch(base + path, {
      method,
      headers,
      body: body === undefined ? undefined : JSON.stringify(body),
      credentials: 'same-origin',
    });
  } catch {
    throw new ApiError(0, [{ code: 'NETWORK_ERROR', message: 'Cannot reach the AMS server. Check that it is running.' }]);
  }

  if (response.status === 401 && retry && accessToken) {
    const session = await refreshSession();
    if (session) return send<T>(method, path, body, false);
    onSessionEnded?.();
  }

  const envelope = await readEnvelope<T>(response);
  if (!response.ok || !envelope?.success) {
    const errors = envelope?.errors?.length
      ? envelope.errors
      : [{ code: `HTTP_${response.status}`, message: `The server answered ${response.status} ${response.statusText}.` }];
    throw new ApiError(response.status, errors, envelope?.meta?.correlationId ?? response.headers.get('X-Correlation-Id') ?? undefined);
  }

  return envelope;
}

export const api = {
  get: async <T>(path: string) => (await send<T>('GET', path)).data as T,
  post: async <T>(path: string, body?: unknown) => (await send<T>('POST', path, body ?? {})).data as T,
  put: async <T>(path: string, body: unknown) => (await send<T>('PUT', path, body)).data as T,
  delete: async <T>(path: string) => (await send<T>('DELETE', path)).data as T,
};

/** Downloads a file (for example a CSV export) with the signed-in user's token and offers it to the browser. */
export async function download(path: string, fallbackName: string, retry = true): Promise<void> {
  const headers: Record<string, string> = { 'X-Correlation-Id': newCorrelationId() };
  if (accessToken) headers.Authorization = `Bearer ${accessToken}`;
  const response = await fetch(base + path, { headers, credentials: 'same-origin' });
  if (response.status === 401 && retry && accessToken && (await refreshSession())) return download(path, fallbackName, false);
  if (!response.ok) {
    const envelope = await readEnvelope<unknown>(response);
    throw new ApiError(response.status, envelope?.errors?.length ? envelope.errors : [{ code: `HTTP_${response.status}`, message: `The download failed (${response.status}).` }], envelope?.meta?.correlationId);
  }
  const name = /filename="?([^";]+)"?/.exec(response.headers.get('content-disposition') ?? '')?.[1] ?? fallbackName;
  const url = URL.createObjectURL(await response.blob());
  const a = document.createElement('a');
  a.href = url;
  a.download = name;
  document.body.appendChild(a);
  a.click();
  a.remove();
  window.setTimeout(() => URL.revokeObjectURL(url), 10_000);
}

/** Fetches a file with the signed-in user's token and returns an object URL for it (for example to show a photo). Revoke it when done. */
export async function blobUrl(path: string, retry = true): Promise<string> {
  const headers: Record<string, string> = { 'X-Correlation-Id': newCorrelationId() };
  if (accessToken) headers.Authorization = `Bearer ${accessToken}`;
  const response = await fetch(base + path, { headers, credentials: 'same-origin' });
  if (response.status === 401 && retry && accessToken && (await refreshSession())) return blobUrl(path, false);
  if (!response.ok) throw new ApiError(response.status, [{ code: `HTTP_${response.status}`, message: `The file could not be loaded (${response.status}).` }]);
  return URL.createObjectURL(await response.blob());
}

/** Uses the refresh cookie to get a new access token. Concurrent callers share one request, since each cookie works once. */
export function refreshSession(): Promise<WebSession | null> {
  refreshing ??= (async () => {
    try {
      const response = await fetch(`${base}/auth/web/refresh`, {
        method: 'POST',
        headers: { 'X-AMS-Client': 'web', Accept: 'application/json' },
        credentials: 'same-origin',
      });
      const envelope = await readEnvelope<WebSession>(response);
      const session = response.ok && envelope?.success ? envelope.data : null;
      setAccessToken(session?.accessToken ?? null);
      return session;
    } catch {
      return null;
    } finally {
      refreshing = null;
    }
  })();
  return refreshing;
}

export async function signIn(tenantCode: string, userName: string, password: string): Promise<WebSession> {
  const session = await api.post<WebSession>('/auth/web/login', { tenantCode, userName, password });
  setAccessToken(session.accessToken);
  clearNavState();
  return session;
}

/** Every menu section starts folded after sign-in: forget which ones were open (see SideNav). */
function clearNavState() {
  try { sessionStorage.removeItem('ams.nav.open'); localStorage.removeItem('ams.nav.open'); } catch { /* storage unavailable */ }
}

export async function signOut(): Promise<void> {
  try {
    await fetch(`${base}/auth/web/logout`, { method: 'POST', headers: { 'X-AMS-Client': 'web' }, credentials: 'same-origin' });
  } finally {
    setAccessToken(null);
    clearNavState();
  }
}

/** Uploads a file as multipart form data with the signed-in user's token. */
export async function upload<T>(path: string, file: File, fields: Record<string, string> = {}, retry = true): Promise<T> {
  const form = new FormData();
  form.append('file', file);
  for (const [k, v] of Object.entries(fields)) form.append(k, v);
  const headers: Record<string, string> = { Accept: 'application/json', 'X-Correlation-Id': newCorrelationId() };
  if (accessToken) headers.Authorization = `Bearer ${accessToken}`;
  let response: Response;
  try {
    response = await fetch(base + path, { method: 'POST', headers, body: form, credentials: 'same-origin' });
  } catch {
    throw new ApiError(0, [{ code: 'NETWORK_ERROR', message: 'Cannot reach the AMS server. Check that it is running.' }]);
  }
  if (response.status === 401 && retry && accessToken && (await refreshSession())) return upload<T>(path, file, fields, false);
  const envelope = await readEnvelope<T>(response);
  if (!response.ok || !envelope?.success) {
    const errors = envelope?.errors?.length ? envelope.errors : [{ code: `HTTP_${response.status}`, message: `The upload failed (${response.status}).` }];
    throw new ApiError(response.status, errors, envelope?.meta?.correlationId);
  }
  return envelope.data as T;
}
