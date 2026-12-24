/* eslint-disable react-refresh/only-export-components */
import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState,
  type ReactNode,
} from 'react';
import { useQueryClient } from '@tanstack/react-query';
import i18n from '../i18n';
import { api } from '../api/endpoints';
import { refreshAccessToken, setSessionExpiredHandler } from '../api/http';
import {
  clearSession,
  getRefreshToken,
  getStoredSession,
  rolesFromToken,
  saveSession,
  setTokens,
  subjectFromToken,
} from '../api/tokenStore';
import type { StoredSession } from '../api/tokenStore';

export type AuthStatus = 'initializing' | 'anonymous' | 'needs-tablespace' | 'authenticated';

interface AuthState {
  status: AuthStatus;
  userName: string;
  roles: string[];
  tablespaces: string[];
  tablespace: string | null;
}

interface AuthContextValue extends AuthState {
  isRoot: boolean;
  login: (user: string, password: string) => Promise<void>;
  selectTablespace: (tablespace: string) => void;
  logout: () => void;
  changePassword: (currentPassword: string, newPassword: string) => Promise<void>;
}

const INITIAL_STATE: AuthState = {
  status: 'initializing',
  userName: '',
  roles: [],
  tablespaces: [],
  tablespace: null,
};

const ANONYMOUS_STATE: AuthState = {
  status: 'anonymous',
  userName: '',
  roles: [],
  tablespaces: [],
  tablespace: null,
};

const AuthContext = createContext<AuthContextValue | null>(null);

function persist(state: AuthState, tablespace: string | null): StoredSession {
  const session: StoredSession = {
    userName: state.userName,
    roles: state.roles,
    tablespaces: state.tablespaces,
    tablespace,
  };
  saveSession(session);
  return session;
}

export function AuthProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient();
  const [state, setState] = useState<AuthState>(INITIAL_STATE);
  const stateRef = useRef(state);
  stateRef.current = state;

  const logout = useCallback(() => {
    clearSession();
    setState(ANONYMOUS_STATE);
    queryClient.clear();
  }, [queryClient]);

  useEffect(() => {
    setSessionExpiredHandler(logout);
    return () => setSessionExpiredHandler(null);
  }, [logout]);

  useEffect(() => {
    let cancelled = false;
    (async () => {
      const refreshToken = getRefreshToken();
      if (!refreshToken) {
        if (!cancelled) setState(ANONYMOUS_STATE);
        return;
      }

      const token = await refreshAccessToken();
      if (cancelled) return;
      if (!token) {
        clearSession();
        setState(ANONYMOUS_STATE);
        return;
      }

      const stored = getStoredSession();
      const roles = rolesFromToken(token);
      const userName = subjectFromToken(token) || stored?.userName || '';
      const tablespaces = stored?.tablespaces ?? [];
      const tablespace =
        stored?.tablespace && tablespaces.includes(stored.tablespace) ? stored.tablespace : null;

      if (tablespace) {
        saveSession({ userName, roles, tablespaces, tablespace });
        setState({ status: 'authenticated', userName, roles, tablespaces, tablespace });
      } else {
        setState({ status: 'needs-tablespace', userName, roles, tablespaces, tablespace: null });
      }
    })();
    return () => {
      cancelled = true;
    };
  }, []);

  const login = useCallback(async (user: string, password: string) => {
    const response = await api.login(user, password);
    setTokens(response.token, response.refreshToken);
    const roles = response.roles?.length ? response.roles : rolesFromToken(response.token);
    const userName = subjectFromToken(response.token) || user;
    const tablespaces = response.tablespaces ?? [];

    if (tablespaces.length === 0) {
      clearSession();
      throw new Error(i18n.t('auth.noTablespaces'));
    }

    if (tablespaces.length === 1) {
      const tablespace = tablespaces[0];
      const next: AuthState = {
        status: 'authenticated',
        userName,
        roles,
        tablespaces,
        tablespace,
      };
      persist(next, tablespace);
      setState(next);
    } else {
      const next: AuthState = {
        status: 'needs-tablespace',
        userName,
        roles,
        tablespaces,
        tablespace: null,
      };
      persist(next, null);
      setState(next);
    }
  }, []);

  const selectTablespace = useCallback(
    (tablespace: string) => {
      const prev = stateRef.current;
      if (!prev.tablespaces.includes(tablespace)) return;
      saveSession({
        userName: prev.userName,
        roles: prev.roles,
        tablespaces: prev.tablespaces,
        tablespace,
      });
      queryClient.clear();
      setState({ ...prev, status: 'authenticated', tablespace });
    },
    [queryClient],
  );

  const changePassword = useCallback(async (currentPassword: string, newPassword: string) => {
    const pair = await api.changePassword(currentPassword, newPassword);
    setTokens(pair.token, pair.refreshToken);
    const tokenRoles = rolesFromToken(pair.token);
    setState((prev) => {
      const next: AuthState = {
        ...prev,
        userName: subjectFromToken(pair.token) || prev.userName,
        roles: tokenRoles.length ? tokenRoles : prev.roles,
      };
      persist(next, next.tablespace);
      return next;
    });
  }, []);

  const isRoot = state.roles.includes('root');
  const value = useMemo<AuthContextValue>(
    () => ({ ...state, isRoot, login, selectTablespace, logout, changePassword }),
    [state, isRoot, login, selectTablespace, logout, changePassword],
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth(): AuthContextValue {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuth must be used within AuthProvider');
  return ctx;
}
