import i18n from '../i18n';
import { apiUrl } from '../config';
import { currentLanguageTag } from '../i18n/language';
import { ApiError, SessionExpiredError } from './errors';
import {
  clearSession,
  getAccessToken,
  getRefreshToken,
  getStoredSession,
  setTokens,
} from './tokenStore';
import type { TokenPair } from './types';

export interface ApiRequestOptions {
  method?: string;
  body?: unknown;
  rawBody?: string;
  auth?: boolean;
  tablespace?: boolean;
  signal?: AbortSignal;
  headers?: Record<string, string>;
}

const NO_REFRESH_PATHS = ['/api/auth/login', '/api/auth/refresh'];
const TABLESPACE_PREFIXES = [
  '/api/accounts',
  '/api/transactions',
  '/api/report',
  '/api/olap',
  '/api/balances',
  '/api/base-currency',
];

let refreshPromise: Promise<string | null> | null = null;
let sessionExpiredHandler: (() => void) | null = null;

export function setSessionExpiredHandler(handler: (() => void) | null): void {
  sessionExpiredHandler = handler;
}

function needsTablespace(path: string): boolean {
  return TABLESPACE_PREFIXES.some(
    (prefix) => path === prefix || path.startsWith(prefix + '/') || path.startsWith(prefix + '?'),
  );
}

async function rawFetch(url: string, init: RequestInit): Promise<Response> {
  try {
    return await fetch(url, init);
  } catch (error) {
    if (error instanceof ApiError) throw error;
    throw new ApiError(0, i18n.t('errors.network'));
  }
}

export async function refreshAccessToken(): Promise<string | null> {
  if (refreshPromise) return refreshPromise;
  const refreshToken = getRefreshToken();
  if (!refreshToken) return null;

  refreshPromise = (async () => {
    try {
      const response = await rawFetch(apiUrl('/api/auth/refresh'), {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          'Accept-Language': currentLanguageTag(),
        },
        body: JSON.stringify({ refreshToken }),
      });
      if (!response.ok) {
        clearSession();
        return null;
      }
      const data = (await response.json()) as TokenPair;
      if (!data.token) {
        clearSession();
        return null;
      }
      setTokens(data.token, data.refreshToken || refreshToken);
      return data.token;
    } catch {
      clearSession();
      return null;
    } finally {
      refreshPromise = null;
    }
  })();

  return refreshPromise;
}

function buildHeaders(path: string, options: ApiRequestOptions): Record<string, string> {
  const { auth = true, body, rawBody } = options;
  const headers: Record<string, string> = {
    'Accept-Language': currentLanguageTag(),
    ...(options.headers ?? {}),
  };
  if (body !== undefined || rawBody !== undefined) headers['Content-Type'] = 'application/json';
  if (auth) {
    const token = getAccessToken();
    if (token) headers.Authorization = `Bearer ${token}`;
    if (options.tablespace ?? needsTablespace(path)) {
      const tablespace = getStoredSession()?.tablespace;
      if (tablespace) headers['X-Hb-Tablespace'] = tablespace;
    }
  }
  return headers;
}

async function readErrorMessage(response: Response): Promise<string | undefined> {
  try {
    const text = await response.text();
    if (!text) return undefined;
    try {
      const parsed = JSON.parse(text) as { error?: unknown };
      if (typeof parsed.error === 'string' && parsed.error.trim()) return parsed.error;
    } catch {
      // not JSON
    }
    return text.trim().slice(0, 500) || undefined;
  } catch {
    return undefined;
  }
}

async function parseSuccess<T>(response: Response): Promise<T> {
  const text = await response.text();
  if (!text) return undefined as T;
  const contentType = response.headers.get('content-type') ?? '';
  if (contentType.includes('json')) return JSON.parse(text) as T;
  try {
    return JSON.parse(text) as T;
  } catch {
    return text as unknown as T;
  }
}

async function send<T>(path: string, options: ApiRequestOptions, retried: boolean): Promise<T> {
  const { method = 'GET', body, rawBody, auth = true, signal } = options;
  const response = await rawFetch(apiUrl(path), {
    method,
    headers: buildHeaders(path, options),
    signal,
    body: rawBody ?? (body === undefined ? undefined : JSON.stringify(body)),
  });

  const refreshable = auth && !NO_REFRESH_PATHS.some((prefix) => path.startsWith(prefix));
  if (response.status === 401 && refreshable && !retried) {
    const token = await refreshAccessToken();
    if (!token) {
      sessionExpiredHandler?.();
      throw new SessionExpiredError();
    }
    return send<T>(path, options, true);
  }

  if (!response.ok) {
    const message = await readErrorMessage(response);
    throw new ApiError(
      response.status,
      message ?? i18n.t('errors.httpStatus', { status: response.status }),
    );
  }

  return parseSuccess<T>(response);
}

export function apiFetch<T>(path: string, options: ApiRequestOptions = {}): Promise<T> {
  return send<T>(path, options, false);
}

export const __testing = {
  resetRefreshPromise(): void {
    refreshPromise = null;
  },
};
