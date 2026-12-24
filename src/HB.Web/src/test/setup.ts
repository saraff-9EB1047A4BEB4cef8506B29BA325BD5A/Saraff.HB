import '@testing-library/jest-dom/vitest';
import { afterAll, afterEach, beforeAll, vi } from 'vitest';
import { cleanup } from '@testing-library/react';
import i18n from '../i18n';
import { applyLanguage } from '../i18n/language';
import { clearSession } from '../api/tokenStore';
import { __testing, setSessionExpiredHandler } from '../api/http';
import { server } from './server';

function ensureStorage(name: 'localStorage' | 'sessionStorage') {
  try {
    const existing = window[name] as Storage | undefined;
    if (existing && typeof existing.getItem === 'function') return;
  } catch {
    // fall through to the in-memory replacement
  }
  const data = new Map<string, string>();
  const storage: Storage = {
    get length() {
      return data.size;
    },
    clear() {
      data.clear();
    },
    getItem(key: string) {
      return data.has(key) ? (data.get(key) ?? null) : null;
    },
    key(index: number) {
      return [...data.keys()][index] ?? null;
    },
    removeItem(key: string) {
      data.delete(key);
    },
    setItem(key: string, value: string) {
      data.set(key, String(value));
    },
  };
  Object.defineProperty(window, name, { value: storage, configurable: true, writable: true });
  try {
    Object.defineProperty(globalThis, name, { value: storage, configurable: true, writable: true });
  } catch {
    // ignore
  }
}

ensureStorage('localStorage');
ensureStorage('sessionStorage');

beforeAll(() => {
  server.listen({ onUnhandledRequest: 'error' });
  if (!window.matchMedia) {
    Object.defineProperty(window, 'matchMedia', {
      writable: true,
      value: vi.fn().mockImplementation((query: string) => ({
        matches: false,
        media: query,
        onchange: null,
        addListener: vi.fn(),
        removeListener: vi.fn(),
        addEventListener: vi.fn(),
        removeEventListener: vi.fn(),
        dispatchEvent: vi.fn(),
      })),
    });
  }
  if (!globalThis.ResizeObserver) {
    globalThis.ResizeObserver = class {
      observe() {
        // noop
      }
      unobserve() {
        // noop
      }
      disconnect() {
        // noop
      }
    } as unknown as typeof ResizeObserver;
  }
});

afterEach(async () => {
  cleanup();
  server.resetHandlers();
  clearSession();
  clearSessionStorage();
  __testing.resetRefreshPromise();
  setSessionExpiredHandler(null);
  document.documentElement.lang = 'ru';
  document.title = '';
  await applyLanguage('ru');
});

afterAll(() => {
  server.close();
});

function clearSessionStorage() {
  try {
    window.localStorage.clear();
    window.sessionStorage.clear();
  } catch {
    // ignore
  }
}

void i18n;
