import { serializeTransactionPayload } from './decimalJson';
import { apiFetch } from './http';
import type {
  Account,
  TransactionPayload,
  AdminAcl,
  AdminMembership,
  AdminSubject,
  AdminTablespace,
  BaseCurrencyResponse,
  CurrencyBalance,
  HealthResponse,
  LoginResponse,
  OlapExport,
  OlapResult,
  ReportNode,
  TokenPair,
  Transaction,
  HbOlapDetailLevel,
} from './types';

function withQuery(path: string, params: Record<string, string | number | boolean | undefined>): string {
  const search = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    if (value === undefined || value === '') continue;
    search.set(key, String(value));
  }
  const qs = search.toString();
  return qs ? `${path}?${qs}` : path;
}

export const api = {
  health: () => apiFetch<HealthResponse>('/api/health', { auth: false }),

  login: (user: string, password: string) =>
    apiFetch<LoginResponse>('/api/auth/login', {
      method: 'POST',
      body: { user, password },
      auth: false,
    }),

  changePassword: (currentPassword: string, newPassword: string) =>
    apiFetch<TokenPair>('/api/auth/change-password', {
      method: 'POST',
      body: { currentPassword, newPassword },
    }),

  getAccounts: () => apiFetch<Account[]>('/api/accounts'),
  getAccount: (id: number) => apiFetch<Account>(`/api/accounts/${id}`),
  createAccount: (account: Omit<Account, 'id'> & { id?: number }) =>
    apiFetch<number>('/api/accounts', { method: 'POST', body: account }),
  updateAccount: (account: Account) =>
    apiFetch<number>(`/api/accounts/${account.id}`, { method: 'PUT', body: account }),
  deleteAccount: (id: number) => apiFetch<void>(`/api/accounts/${id}`, { method: 'DELETE' }),
  mergeAccount: (id: number, destinationId: number) =>
    apiFetch<number>(`/api/accounts/${id}/merge`, { method: 'POST', body: { destinationId } }),
  moveAccount: (id: number, groupId: number) =>
    apiFetch<number>(`/api/accounts/${id}/move`, { method: 'POST', body: { groupId } }),

  getTransactions: () => apiFetch<Transaction[]>('/api/transactions'),
  createTransaction: (transaction: TransactionPayload) =>
    apiFetch<number>('/api/transactions', {
      method: 'POST',
      rawBody: serializeTransactionPayload(transaction),
    }),
  updateTransaction: (transaction: TransactionPayload & { id: number }) =>
    apiFetch<number>(`/api/transactions/${transaction.id}`, {
      method: 'PUT',
      rawBody: serializeTransactionPayload(transaction),
    }),
  deleteTransaction: (id: number) => apiFetch<void>(`/api/transactions/${id}`, { method: 'DELETE' }),

  getReport: (path: string | null, start?: string, end?: string) =>
    apiFetch<ReportNode[]>(withQuery('/api/report', { path: path ?? undefined, start, end })),
  getOlapCatalog: (level: HbOlapDetailLevel, start?: string, end?: string) =>
    apiFetch<OlapResult[]>(
      withQuery('/api/olap', { level, start, end, catalog: true }),
    ),
  getOlapReport: (level: HbOlapDetailLevel, code: string, start?: string, end?: string) =>
    apiFetch<OlapResult>(withQuery('/api/olap', { level, start, end, code })),
  getOlapExport: (level: HbOlapDetailLevel, code: string, start?: string, end?: string) =>
    apiFetch<OlapExport>(withQuery('/api/olap', { level, start, end, code, export: true })),

  getBalances: () => apiFetch<CurrencyBalance[]>('/api/balances'),
  getBaseCurrency: () => apiFetch<BaseCurrencyResponse>('/api/base-currency'),

  adminGetUsers: () => apiFetch<AdminSubject[]>('/api/admin/users'),
  adminCreateUser: (name: string, password: string) =>
    apiFetch<AdminSubject>('/api/admin/users', { method: 'POST', body: { name, password } }),
  adminResetPassword: (id: number, password: string) =>
    apiFetch<void>(`/api/admin/subjects/${id}/password`, { method: 'POST', body: { password } }),
  adminDeleteSubject: (id: number) =>
    apiFetch<void>(`/api/admin/subjects/${id}`, { method: 'DELETE' }),
  adminGetGroups: () => apiFetch<AdminSubject[]>('/api/admin/groups'),
  adminCreateGroup: (name: string) =>
    apiFetch<AdminSubject>('/api/admin/groups', { method: 'POST', body: { name } }),
  adminGetMemberships: () => apiFetch<AdminMembership[]>('/api/admin/memberships'),
  adminAddMembership: (groupId: number, subjectId: number) =>
    apiFetch<AdminMembership>('/api/admin/memberships', {
      method: 'POST',
      body: { groupId, subjectId },
    }),
  adminRemoveMembership: (id: number) =>
    apiFetch<void>(`/api/admin/memberships/${id}`, { method: 'DELETE' }),
  adminGetTablespaces: () => apiFetch<AdminTablespace[]>('/api/admin/tablespaces'),
  adminCreateTablespace: (name: string) =>
    apiFetch<AdminTablespace>('/api/admin/tablespaces', { method: 'POST', body: { name } }),
  adminDeleteTablespace: (id: number) =>
    apiFetch<void>(`/api/admin/tablespaces/${id}`, { method: 'DELETE' }),
  adminGetAcl: () => apiFetch<AdminAcl[]>('/api/admin/acl'),
  adminGrantAcl: (subjectId: number, objectId: number, permissions = 1) =>
    apiFetch<AdminAcl>('/api/admin/acl', {
      method: 'POST',
      body: { subjectId, objectId, permissions },
    }),
  adminRevokeAcl: (id: number) => apiFetch<void>(`/api/admin/acl/${id}`, { method: 'DELETE' }),
};
