import '../test/setup';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { http, HttpResponse } from 'msw';
import { server } from '../test/server';
import i18n from '../i18n';
import { api } from './endpoints';
import { apiFetch } from './http';
import { ApiError, SessionExpiredError } from './errors';
import { getRefreshToken, saveSession, setTokens } from './tokenStore';
import type { LoginResponse } from './types';

const BASE = 'http://localhost:60438';

function captureHeaders() {
  const box: { headers: Headers | null } = { headers: null };
  return {
    set(headers: Headers) {
      box.headers = headers;
    },
    get(name: string): string | null {
      return box.headers?.get(name) ?? null;
    },
  };
}

beforeEach(() => {
  window.__HB_CONFIG__ = { apiBaseUrl: BASE };
  saveSession({
    userName: 'admin',
    roles: ['root'],
    tablespaces: ['primary'],
    tablespace: 'primary',
  });
  setTokens('access-1', 'refresh-1');
});

describe('apiFetch', () => {
  it('sends Authorization, X-Hb-Tablespace and Accept-Language', async () => {
    const captured = captureHeaders();
    server.use(
      http.get(`${BASE}/api/accounts`, ({ request }) => {
        captured.set(request.headers);
        return HttpResponse.json([]);
      }),
    );

    await apiFetch('/api/accounts');

    expect(captured.get('authorization')).toBe('Bearer access-1');
    expect(captured.get('x-hb-tablespace')).toBe('primary');
    expect(captured.get('accept-language')).toBe('ru');
  });

  it('omits Authorization on login and follows the active UI language', async () => {
    await i18n.changeLanguage('en');
    const captured = captureHeaders();
    server.use(
      http.post(`${BASE}/api/auth/login`, ({ request }) => {
        captured.set(request.headers);
        const body: LoginResponse = {
          token: 't',
          refreshToken: 'r',
          roles: ['root'],
          tablespaces: ['primary'],
        };
        return HttpResponse.json(body);
      }),
    );

    const response = await apiFetch<LoginResponse>('/api/auth/login', {
      method: 'POST',
      body: { user: 'admin', password: 'admin123' },
      auth: false,
    });

    expect(response.token).toBe('t');
    expect(captured.get('authorization')).toBeNull();
    expect(captured.get('accept-language')).toBe('en');
  });

  it('refreshes once on 401 and retries the original request', async () => {
    let accountCalls = 0;
    let refreshCalls = 0;
    server.use(
      http.get(`${BASE}/api/accounts`, ({ request }) => {
        accountCalls += 1;
        if (request.headers.get('authorization') === 'Bearer access-2') {
          return HttpResponse.json([{ id: 1 }]);
        }
        return HttpResponse.json({ error: 'expired' }, { status: 401 });
      }),
      http.post(`${BASE}/api/auth/refresh`, () => {
        refreshCalls += 1;
        return HttpResponse.json({ token: 'access-2', refreshToken: 'refresh-2' });
      }),
    );

    const result = await apiFetch<{ id: number }[]>('/api/accounts');

    expect(result).toEqual([{ id: 1 }]);
    expect(accountCalls).toBe(2);
    expect(refreshCalls).toBe(1);
    expect(getRefreshToken()).toBe('refresh-2');
  });

  it('shares a single refresh request between concurrent 401 responses', async () => {
    let refreshCalls = 0;
    server.use(
      http.get(`${BASE}/api/accounts`, ({ request }) => {
        if (request.headers.get('authorization') === 'Bearer access-2') {
          return HttpResponse.json([]);
        }
        return HttpResponse.json({ error: 'expired' }, { status: 401 });
      }),
      http.post(`${BASE}/api/auth/refresh`, async () => {
        refreshCalls += 1;
        await new Promise((resolve) => setTimeout(resolve, 10));
        return HttpResponse.json({ token: 'access-2', refreshToken: 'refresh-2' });
      }),
    );

    await Promise.all([
      apiFetch('/api/accounts'),
      apiFetch('/api/accounts'),
      apiFetch('/api/accounts'),
    ]);

    expect(refreshCalls).toBe(1);
  });

  it('notifies about an expired session when refresh fails', async () => {
    const expired = vi.fn();
    const { setSessionExpiredHandler } = await import('./http');
    setSessionExpiredHandler(expired);
    server.use(
      http.get(`${BASE}/api/accounts`, () =>
        HttpResponse.json({ error: 'expired' }, { status: 401 }),
      ),
      http.post(`${BASE}/api/auth/refresh`, () =>
        HttpResponse.json({ error: 'session expired' }, { status: 401 }),
      ),
    );

    await expect(apiFetch('/api/accounts')).rejects.toBeInstanceOf(SessionExpiredError);
    expect(expired).toHaveBeenCalledTimes(1);
    expect(getRefreshToken()).toBeNull();
  });

  it('does not log out on domain 401 errors returned after refresh retry', async () => {
    const expired = vi.fn();
    const { setSessionExpiredHandler } = await import('./http');
    setSessionExpiredHandler(expired);
    let refreshCalls = 0;
    server.use(
      http.get(`${BASE}/api/accounts`, () =>
        HttpResponse.json({ error: 'Сумма должна быть больше нуля' }, { status: 401 }),
      ),
      http.post(`${BASE}/api/auth/refresh`, () => {
        refreshCalls += 1;
        return HttpResponse.json({ token: 'access-2', refreshToken: 'refresh-2' });
      }),
    );

    await expect(apiFetch('/api/accounts')).rejects.toMatchObject({
      status: 401,
      message: 'Сумма должна быть больше нуля',
    });
    expect(refreshCalls).toBe(1);
    expect(expired).not.toHaveBeenCalled();
  });

  it('uses localized fallback messages for HTTP and network errors', async () => {
    server.use(
      http.get(`${BASE}/api/accounts`, () => new HttpResponse(null, { status: 500 })),
    );
    await expect(apiFetch('/api/accounts')).rejects.toMatchObject({
      status: 500,
      message: 'Ошибка сервера (HTTP 500)',
    });

    await i18n.changeLanguage('en');
    await expect(apiFetch('/api/accounts')).rejects.toMatchObject({
      status: 500,
      message: 'Server error (HTTP 500)',
    });

    server.use(http.get(`${BASE}/api/accounts`, () => HttpResponse.error()));
    const error = await apiFetch('/api/accounts').catch((reason: unknown) => reason);
    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).status).toBe(0);
    expect((error as ApiError).message).toBe('Could not reach the server');
  });

  it('sends transaction amounts as exact JSON numeric literals', async () => {
    let requestBody = '';
    server.use(
      http.post(`${BASE}/api/transactions`, async ({ request }) => {
        requestBody = await request.text();
        return HttpResponse.json(1);
      }),
    );

    await api.createTransaction({
      date: '2026-03-19T00:00:00',
      debitAccountId: 1,
      creditAccountId: 2,
      amount: '1000000000000.0001',
      quantity: '1',
      comment: '',
      operationKind: 0,
      counterpartyName: null,
    });

    expect(requestBody).toContain('"amount":1000000000000.0001');
    expect(requestBody).toContain('"quantity":1');
  });

  it('does not attach a tablespace header to admin requests', async () => {
    const captured = captureHeaders();
    server.use(
      http.get(`${BASE}/api/admin/users`, ({ request }) => {
        captured.set(request.headers);
        return HttpResponse.json([]);
      }),
    );

    await apiFetch('/api/admin/users');

    expect(captured.get('x-hb-tablespace')).toBeNull();
    expect(captured.get('authorization')).toBe('Bearer access-1');
  });
});
