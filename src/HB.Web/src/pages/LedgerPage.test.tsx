import '../test/setup';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from 'antd';
import dayjs from 'dayjs';
import { MemoryRouter } from 'react-router-dom';
import { expect, it, vi } from 'vitest';
import { AccountDomain, AccountKind, OperationKind, type Account, type Transaction } from '../api/types';
import { LedgerPage } from './LedgerPage';

vi.mock('../components/ReportTree', () => ({
  ReportTree: ({ rootPath, start, end }: { rootPath: string; start?: string; end?: string }) => (
    <output>{[rootPath, start, end].join(':')}</output>
  ),
}));

vi.mock('../components/GuidedOperationModal', () => ({
  GuidedOperationModal: ({ open, domain, initialDate }: { open: boolean; domain: string; initialDate?: string }) => (
    open ? <output>{[domain, initialDate].join(':')}</output> : null
  ),
}));

const date = '2026-01-15';
const accounts: Account[] = [
  { id: 1, code: '1.120', name: 'Cash', domain: AccountDomain.Currency, currencyCode: 'BYN' },
  { id: 2, code: '3.120', name: 'Savings fixture', domain: AccountDomain.Deposit, currencyCode: null },
  { id: 3, code: '6.120', name: 'Debtor fixture', domain: AccountDomain.Liability, currencyCode: null },
  { id: 4, code: '2.120', name: 'Dollars', domain: AccountDomain.Currency, currencyCode: 'USD' },
].map((account) => ({ ...account, kind: AccountKind.Article, description: '', parentAccountId: null }));

function renderLedger(kind: 'expenses' | 'profits' | 'deposits' | 'liabilities' | 'currency', search = `?day=${date}`) {
  const client = new QueryClient({ defaultOptions: { queries: { staleTime: Infinity } } });
  const row = { date: `${date}T12:00:00`, amount: 40, quantity: 1, counterpartyName: null, comment: 'Private note' };
  client.setQueryData(['accounts'], accounts);
  client.setQueryData<Transaction[]>(['transactions'], [
    { ...row, id: 1, debitAccountId: 1, creditAccountId: 2, operationKind: OperationKind.DepositTopUp },
    { ...row, id: 2, debitAccountId: 1, creditAccountId: 3, operationKind: OperationKind.Receivable },
    { ...row, id: 3, debitAccountId: 4, creditAccountId: 1, quantity: 10, operationKind: OperationKind.Sale },
  ]);
  render(<QueryClientProvider client={client}><MemoryRouter initialEntries={[`/${kind}${search}`]}>
    <App><LedgerPage kind={kind} /></App>
  </MemoryRouter></QueryClientProvider>);
}

it.each(['expenses', 'profits', 'currency', 'deposits', 'liabilities'] as const)('defaults %s to the current calendar month', (kind) => {
  renderLedger(kind, '');
  const today = dayjs();
  expect(screen.getByText(`${kind}:${today.startOf('month').format('YYYY-MM-DD')}:${today.endOf('month').format('YYYY-MM-DD')}`)).toBeInTheDocument();
});

it('allows an explicit all-time period and a custom range', async () => {
  const user = userEvent.setup();
  renderLedger('deposits', '?start=2026-01-01&end=2026-02-01');
  expect(screen.getByText('deposits:2026-01-01:2026-02-01')).toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: 'Выбор периода' }));
  await user.click(await screen.findByRole('menuitem', { name: 'За всё время' }));
  expect(screen.getByText('deposits::')).toBeInTheDocument();
});

it.each([
  ['deposits', 'Savings fixture', 'Debtor fixture', 'Добавить операцию по депозиту'],
  ['liabilities', 'Debtor fixture', 'Savings fixture', 'Добавить операцию по обязательству'],
] as const)('shows name-only %s rows and opens add in the selected day', async (kind, included, excluded, add) => {
  const user = userEvent.setup();
  renderLedger(kind);
  const table = within(screen.getByRole('table'));
  expect(table.getByText(included)).toBeInTheDocument();
  expect(table.queryByText(excluded)).not.toBeInTheDocument();
  expect(table.queryByText(/\.120|Private note/)).not.toBeInTheDocument();
  expect(screen.getByText(`${kind}:${date}:${date}`)).toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: new RegExp(add) }));
  expect(screen.getByText(`${kind}:${date}`)).toBeInTheDocument();
});

it('shows given and received amounts in sale order rather than debit and credit codes', () => {
  renderLedger('currency');
  const table = within(screen.getByRole('table'));
  expect(table.getByRole('columnheader', { name: 'Отдать' })).toBeInTheDocument();
  expect(table.getByRole('columnheader', { name: 'Получить' })).toBeInTheDocument();
  expect(table.getByRole('cell', { name: /10[.,]00\s+USD/ })).toBeInTheDocument();
  expect(table.getByRole('cell', { name: /40[.,]00\s+BYN/ })).toBeInTheDocument();
  expect(table.queryByText(/\.120|Private note/)).not.toBeInTheDocument();
});
