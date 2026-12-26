import '../test/setup';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from 'antd';
import { afterEach, expect, it, vi } from 'vitest';
import { api } from '../api/endpoints';
import { AccountDomain, AccountKind, OperationKind, type Account, type Transaction } from '../api/types';
import { TransactionsPage } from './TransactionsPage';

afterEach(() => {
  vi.restoreAllMocks();
});

vi.mock('../components/GuidedOperationModal', () => ({
  GuidedOperationModal: ({ domain, editing }: { domain: string; editing: Transaction | null }) => (
    <output>{`${domain}:${editing?.id ?? 'new'}`}</output>
  ),
}));

vi.mock('../components/CurrencyOperationModal', async (importOriginal) => ({
  ...await importOriginal<typeof import('../components/CurrencyOperationModal')>(),
  CurrencyOperationModal: ({ editing }: { editing: Transaction | null }) => (
    <output>{`currency:${editing?.id ?? 'new'}`}</output>
  ),
}));

function renderJournal(domain?: 'deposits' | 'liabilities') {
  const queryClient = new QueryClient({ defaultOptions: { queries: { staleTime: Infinity } } });
  const row: Omit<Transaction, 'id' | 'operationKind' | 'comment'> = {
    date: '2026-01-01T12:00:00', debitAccountId: 1, creditAccountId: 2,
    amount: 20, quantity: 1, counterpartyName: null,
  };
  queryClient.setQueryData(['accounts'], []);
  queryClient.setQueryData<Transaction[]>(['transactions'], [
    { ...row, id: 1, operationKind: OperationKind.DepositTopUp, comment: 'Deposit fixture' },
    { ...row, id: 2, operationKind: OperationKind.Payable, comment: 'Liability fixture' },
    { ...row, id: 3, operationKind: OperationKind.Sale, comment: 'Currency fixture' },
  ]);
  render(<QueryClientProvider client={queryClient}><App><TransactionsPage domain={domain} /></App></QueryClientProvider>);
}

it.each([
  ['deposits', 'Deposit fixture', 'Liability fixture', 'Добавить операцию по депозиту'],
  ['liabilities', 'Liability fixture', 'Deposit fixture', 'Добавить операцию по обязательству'],
] as const)('shows only %s and opens the guided entry form', async (domain, included, excluded, add) => {
  const user = userEvent.setup();
  renderJournal(domain);
  expect(screen.getByText(included)).toBeInTheDocument();
  expect(screen.queryByText(excluded)).not.toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: new RegExp(add) }));
  expect(screen.getByText(`${domain}:new`)).toBeInTheDocument();
});

it.each([
  ['Deposit fixture', 'deposits:1'], ['Liability fixture', 'liabilities:2'], ['Currency fixture', 'currency:3'],
])('opens the specialized editor for %s from the full journal', async (entry, editor) => {
  const user = userEvent.setup();
  renderJournal();
  const row = screen.getByRole('row', { name: new RegExp(entry) });
  await user.click(within(row).getByRole('button', { name: 'Изменить' }));
  expect(screen.getByText(editor)).toBeInTheDocument();
});

it('preserves exact decimals when editing a general transaction', async () => {
  const user = userEvent.setup();
  const accounts: Account[] = [
    { id: 1, code: '1.1', name: 'Cash', description: '', kind: AccountKind.Article, parentAccountId: null, domain: AccountDomain.Currency, currencyCode: 'BYN' },
    { id: 2, code: '20.1.1', name: 'Food', description: '', kind: AccountKind.Article, parentAccountId: null, domain: AccountDomain.Expense, currencyCode: null },
  ];
  const edited: Transaction = {
    id: 10, date: '2026-01-01T12:00:00', debitAccountId: 1, creditAccountId: 2,
    amount: 1000000000000, amountText: '1000000000000.0001',
    quantity: 100000000000000, quantityText: '99999999999999.9999',
    comment: 'General fixture', operationKind: OperationKind.None, counterpartyName: null,
  };
  vi.spyOn(api, 'getAccounts').mockResolvedValue(accounts);
  vi.spyOn(api, 'getTransactions').mockResolvedValue([edited]);
  const update = vi.spyOn(api, 'updateTransaction').mockResolvedValue(10);
  const queryClient = new QueryClient({ defaultOptions: { queries: { staleTime: Infinity, retry: false } } });
  queryClient.setQueryData(['accounts'], accounts);
  queryClient.setQueryData<Transaction[]>(['transactions'], [edited]);
  render(<QueryClientProvider client={queryClient}><App><TransactionsPage /></App></QueryClientProvider>);

  const row = screen.getByRole('row', { name: /General fixture/ });
  await user.click(within(row).getByRole('button', { name: 'Изменить' }));
  const dialog = screen.getByRole('dialog');
  expect(within(dialog).getByRole('spinbutton', { name: 'Сумма' })).toHaveValue('1000000000000.0001');
  expect(within(dialog).getByRole('spinbutton', { name: 'Количество' })).toHaveValue('99999999999999.9999');

  await user.click(within(dialog).getByRole('button', { name: 'Сохранить' }));
  await waitFor(() => expect(update).toHaveBeenCalledWith(expect.objectContaining({
    id: 10, amount: '1000000000000.0001', quantity: '99999999999999.9999',
  })));
});
