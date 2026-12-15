import { api, ApiError, refreshSession, setAccessToken } from './client';

const json = (status: number, body: unknown) =>
  new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } });

const session = (token: string) => ({ success: true, data: { accessToken: token, accessTokenExpiresAt: '2030-01-01T00:00:00Z', user: {} }, errors: [], meta: {} });

afterEach(() => {
  vi.restoreAllMocks();
  setAccessToken(null);
});

describe('api client', () => {
  it('refreshes once and retries when the access token has expired', async () => {
    setAccessToken('old');
    const calls: string[] = [];
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = String(input);
      calls.push(`${init?.method} ${url} ${(init?.headers as Record<string, string>)?.Authorization ?? ''}`.trim());
      if (url.endsWith('/auth/web/refresh')) return json(200, session('new'));
      const auth = (init?.headers as Record<string, string>).Authorization;
      return auth === 'Bearer new' ? json(200, { success: true, data: { ok: 1 }, errors: [], meta: {} }) : json(401, { success: false, errors: [{ code: 'UNAUTHENTICATED', message: 'x' }], meta: {} });
    });

    await expect(api.get('/me')).resolves.toEqual({ ok: 1 });
    expect(calls).toEqual(['GET /api/v1/me Bearer old', 'POST /api/v1/auth/web/refresh', 'GET /api/v1/me Bearer new']);
  });

  it('shares one refresh between concurrent callers, because each cookie works once', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockImplementation(async () => json(200, session('t')));
    const [a, b] = await Promise.all([refreshSession(), refreshSession()]);
    expect(a).toBe(b);
    expect(fetchMock).toHaveBeenCalledTimes(1);
    expect((fetchMock.mock.calls[0]![1]!.headers as Record<string, string>)['X-AMS-Client']).toBe('web');
  });

  it('turns an error envelope into an ApiError with field errors', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(json(400, {
      success: false,
      errors: [{ code: 'REQUIRED', message: 'Serial number is required.', field: 'data.SerialNo' }],
      meta: { correlationId: 'abc' },
    }));
    const error = await api.post('/forms/LAPTOP/records', {}).catch((e: unknown) => e);
    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).forField('DATA.serialno')).toHaveLength(1);
    expect((error as ApiError).correlationId).toBe('abc');
  });
});
