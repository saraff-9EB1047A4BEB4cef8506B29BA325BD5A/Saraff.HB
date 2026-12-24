declare global {
  interface Window {
    __HB_CONFIG__?: {
      apiBaseUrl?: string;
    };
  }
}

export function getApiBaseUrl(): string {
  const raw =
    (typeof window !== 'undefined' ? window.__HB_CONFIG__?.apiBaseUrl : undefined) ??
    import.meta.env.VITE_API_BASE_URL ??
    '';
  return String(raw).replace(/\/+$/, '');
}

export function apiUrl(path: string): string {
  const base = getApiBaseUrl();
  return base ? `${base}${path}` : path;
}
