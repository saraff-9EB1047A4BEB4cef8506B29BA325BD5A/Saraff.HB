import '../test/setup';
import { describe, expect, it } from 'vitest';
import {
  clearSession,
  decodeJwt,
  getAccessToken,
  getRefreshToken,
  getStoredSession,
  rolesFromToken,
  saveSession,
  setTokens,
  subjectFromToken,
} from './tokenStore';

function makeToken(payload: Record<string, unknown>): string {
  const encode = (value: Record<string, unknown>) =>
    Buffer.from(JSON.stringify(value))
      .toString('base64')
      .replace(/\+/g, '-')
      .replace(/\//g, '_')
      .replace(/=+$/, '');
  return `${encode({ alg: 'HS256', typ: 'JWT' })}.${encode(payload)}.signature`;
}

describe('tokenStore', () => {
  it('decodes JWT claims (sub, role, exp)', () => {
    const token = makeToken({ sub: 'admin', role: ['root', 'user'], exp: 123456 });
    const payload = decodeJwt(token);
    expect(payload?.sub).toBe('admin');
    expect(payload?.exp).toBe(123456);
    expect(rolesFromToken(token)).toEqual(['root', 'user']);
    expect(subjectFromToken(token)).toBe('admin');
  });

  it('decodes a single role string and tolerates invalid tokens', () => {
    const token = makeToken({ sub: 'alice', role: 'user' });
    expect(rolesFromToken(token)).toEqual(['user']);
    expect(decodeJwt('not-a-jwt')).toBeNull();
    expect(decodeJwt(null)).toBeNull();
    expect(rolesFromToken('garbage')).toEqual([]);
    expect(subjectFromToken('garbage')).toBe('');
  });

  it('keeps access token in memory and refresh token in sessionStorage', () => {
    setTokens('access', 'refresh');
    expect(getAccessToken()).toBe('access');
    expect(getRefreshToken()).toBe('refresh');
    clearSession();
    expect(getAccessToken()).toBeNull();
    expect(getRefreshToken()).toBeNull();
  });

  it('round-trips session data and ignores malformed storage', () => {
    saveSession({
      userName: 'admin',
      roles: ['root'],
      tablespaces: ['primary', 'demo'],
      tablespace: 'primary',
    });
    expect(getStoredSession()).toEqual({
      userName: 'admin',
      roles: ['root'],
      tablespaces: ['primary', 'demo'],
      tablespace: 'primary',
    });

    window.sessionStorage.setItem('hb.session', '{broken');
    expect(getStoredSession()).toBeNull();
  });
});
