import '../test/setup';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from 'antd';
import { expect, it, vi } from 'vitest';
import { OperationKind, type Transaction } from '../api/types';
import { TransactionsPage } from './TransactionsPage';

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
