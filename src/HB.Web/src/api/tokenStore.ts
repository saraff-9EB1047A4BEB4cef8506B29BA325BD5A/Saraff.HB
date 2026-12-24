export interface StoredSession {
  userName: string;
  roles: string[];
  tablespaces: string[];
  tablespace: string | null;
}

export interface JwtPayload {
  sub?: string;
  role?: string | string[];
  exp?: number;
  stamp?: string;
  token_type?: string;
}

const REFRESH_KEY = 'hb.refreshToken';
const SESSION_KEY = 'hb.session';

let accessToken: string | null = null;

export function getAccessToken(): string | null {
  return accessToken;
}

export function getRefreshToken(): string | null {
  try {
    return sessionStorage.getItem(REFRESH_KEY);
  } catch {
    return null;
  }
}

export function saveRefreshToken(token: string): void {
  try {
    sessionStorage.setItem(REFRESH_KEY, token);
  } catch {
    // ignore storage failures
  }
}

export function setTokens(token: string, refreshToken?: string | null): void {
  accessToken = token || null;
  if (refreshToken) saveRefreshToken(refreshToken);
}

export function clearTokens(): void {
  accessToken = null;
  try {
    sessionStorage.removeItem(REFRESH_KEY);
  } catch {
    // ignore
  }
}

export function decodeJwt(token: string | null | undefined): JwtPayload | null {
  if (!token) return null;
  try {
    const parts = token.split('.');
    if (parts.length < 2) return null;
    const base64 = parts[1].replace(/-/g, '+').replace(/_/g, '/');
    const padded = base64 + '='.repeat((4 - (base64.length % 4)) % 4);
    const bytes = Uint8Array.from(atob(padded), (char) => char.charCodeAt(0));
    const json = new TextDecoder().decode(bytes);
    return JSON.parse(json) as JwtPayload;
  } catch {
    return null;
  }
}

export function rolesFromToken(token: string | null | undefined): string[] {
  const payload = decodeJwt(token);
  if (!payload) return [];
  const role = payload.role;
  if (Array.isArray(role)) return role.filter((item): item is string => typeof item === 'string');
  return typeof role === 'string' && role ? [role] : [];
}

export function subjectFromToken(token: string | null | undefined): string {
  return decodeJwt(token)?.sub ?? '';
}

export function getStoredSession(): StoredSession | null {
  try {
    const raw = sessionStorage.getItem(SESSION_KEY);
    if (!raw) return null;
    const parsed = JSON.parse(raw) as Partial<StoredSession>;
    return {
      userName: typeof parsed.userName === 'string' ? parsed.userName : '',
      roles: Array.isArray(parsed.roles)
        ? parsed.roles.filter((item): item is string => typeof item === 'string')
        : [],
      tablespaces: Array.isArray(parsed.tablespaces)
        ? parsed.tablespaces.filter((item): item is string => typeof item === 'string')
        : [],
      tablespace: typeof parsed.tablespace === 'string' ? parsed.tablespace : null,
    };
  } catch {
    return null;
  }
}

export function saveSession(session: StoredSession): void {
  try {
    sessionStorage.setItem(SESSION_KEY, JSON.stringify(session));
  } catch {
    // ignore
  }
}

export function clearSession(): void {
  clearTokens();
  try {
    sessionStorage.removeItem(SESSION_KEY);
  } catch {
    // ignore
  }
}
