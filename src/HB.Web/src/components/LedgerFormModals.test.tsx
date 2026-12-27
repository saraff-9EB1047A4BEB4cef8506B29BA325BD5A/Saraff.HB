import '@testing-library/jest-dom/vitest';
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App, ConfigProvider } from 'antd';
import dayjs from 'dayjs';
import type { ReactElement } from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { api } from '../api/endpoints';
import { AccountDomain, AccountKind, OperationKind, type Account } from '../api/types';
import { datePickerFormat, formatAmountInput } from '../utils/format';
import { ExpenseFormModal } from './ExpenseFormModal';
import { ProfitFormModal } from './ProfitFormModal';

vi.mock('react-i18next', async (importOriginal) => ({
  ...await importOriginal<typeof import('react-i18next')>(),
  useTranslation: () => ({ t: (key: string) => key }),
}));
vi.mock('../hooks/useInvalidateLedger', () => ({ useInvalidateLedger: () => async () => {} }));
vi.mock('../api/endpoints', () => ({
  api: { createTransaction: vi.fn(), updateTransaction: vi.fn(), createAccount: vi.fn() },
}));

const defaultAccount = {
  description: '', kind: AccountKind.Article, parentAccountId: null, currencyCode: null,
};
const accounts: Account[] = [
  { ...defaultAccount, id: 1, code: '1.10', name: 'Cash', domain: AccountDomain.Currency, currencyCode: 'USD', parentAccountId: 9 },
  { ...defaultAccount, id: 2, code: '20.10', name: 'Food', domain: AccountDomain.Expense, kind: AccountKind.Group },
  { ...defaultAccount, id: 3, code: '3', name: 'Salary', domain: AccountDomain.Profit },
  { ...defaultAccount, id: 4, code: '20.10.1', name: 'Groceries', domain: AccountDomain.Expense, parentAccountId: 2 },
  { ...defaultAccount, id: 5, code: '20', name: 'расходы', domain: AccountDomain.Expense, kind: AccountKind.Group },
  { ...defaultAccount, id: 6, code: 'G1', name: 'Legacy', domain: AccountDomain.Expense, kind: AccountKind.Group },
  { ...defaultAccount, id: 8, code: '1.2', name: 'Old cash', domain: AccountDomain.Currency, currencyCode: 'OLD', parentAccountId: 9 },
  { ...defaultAccount, id: 9, code: '1', name: 'Base', domain: AccountDomain.Currency, kind: AccountKind.Group },
];
const accountsWithHiddenEntries: Account[] = [
  ...accounts.map((a) => a.id === 1 ? { ...a, name: '.Cash' } : a),
  { ...defaultAccount, id: 101, code: '20.11', name: '.Hidden group', domain: AccountDomain.Expense, kind: AccountKind.Group },
  { ...defaultAccount, id: 102, code: '20.10.2', name: '.Hidden expense', domain: AccountDomain.Expense, parentAccountId: 2 },
  { ...defaultAccount, id: 103, code: '3.2', name: '.Hidden profit', domain: AccountDomain.Profit },
  { ...defaultAccount, id: 104, code: '1.3', name: 'Hidden by currency code', domain: AccountDomain.Currency, currencyCode: '.H', parentAccountId: 9 },
];
const initialDate = '2026-03-19';

function renderModal(element: ReactElement) {
  render(<ConfigProvider virtual={false} theme={{ token: { motion: false } }}><App>{element}</App></ConfigProvider>);
  return within(screen.getByRole('dialog'));
}

async function selectOption(user: ReturnType<typeof userEvent.setup>, label: string, option: RegExp) {
  await user.click(screen.getByRole('combobox', { name: label }));
  await user.click(await screen.findByRole('option', { name: option }));
}

describe('ledger entry modals', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    vi.mocked(api.createTransaction).mockResolvedValue(10);
    vi.mocked(api.updateTransaction).mockResolvedValue(10);
    vi.mocked(api.createAccount).mockResolvedValue(11);
    vi.stubGlobal('matchMedia', vi.fn(() => ({
      matches: false, addListener: vi.fn(), removeListener: vi.fn(),
      addEventListener: vi.fn(), removeEventListener: vi.fn(),
    })));
    vi.stubGlobal('ResizeObserver', class {
      observe() {}
      unobserve() {}
      disconnect() {}
    });
  });

  afterEach(() => vi.unstubAllGlobals());

  it.each([
    { Modal: ExpenseFormModal, scope: 'expenses', visibleArticle: 'Groceries', hiddenArticle: '.Hidden expense' },
    { Modal: ProfitFormModal, scope: 'profits', visibleArticle: 'Salary', hiddenArticle: '.Hidden profit' },
  ])('hides dot-prefixed entries in $scope dropdowns without defaulting to hidden cash', async ({ Modal, scope, visibleArticle, hiddenArticle }) => {
    const user = userEvent.setup();
    const dialog = renderModal(<Modal open editing={null} accounts={accountsWithHiddenEntries} onClose={vi.fn()} />);

    if (scope === 'expenses') {
      await user.click(dialog.getByRole('combobox', { name: 'expenses.group' }));
      expect(screen.queryByRole('option', { name: '.Hidden group' })).not.toBeInTheDocument();
      await user.click(screen.getByRole('option', { name: 'Food' }));
    }
    await user.click(dialog.getByRole('combobox', { name: `${scope}.article` }));
    const articleOption = await screen.findByRole('option', { name: visibleArticle });
    expect(screen.queryByRole('option', { name: hiddenArticle })).not.toBeInTheDocument();
    await user.click(articleOption);

    expect(dialog.queryByText('.Cash')).not.toBeInTheDocument();
    await user.click(dialog.getByRole('combobox', { name: `${scope}.currency` }));
    expect(screen.getAllByRole('option').map((option) => option.textContent)).toEqual(['Old cash']);
  });

  it.each([
    { name: 'selected', articleName: 'Groceries', articleId: 4, accountCreates: 0 },
    { name: 'free-entry', articleName: 'Snacks', articleId: 11, accountCreates: 1 },
  ])('retains the $name expense article across repeated saves', async ({ name, articleName, articleId, accountCreates }) => {
    const user = userEvent.setup();
    const onClose = vi.fn();
    const dialog = renderModal(<ExpenseFormModal open editing={null} accounts={accounts} initialDate={initialDate} onClose={onClose} />);
    await selectOption(user, 'expenses.group', /^Food$/);
    const article = dialog.getByRole('combobox', { name: 'expenses.article' });
    if (name === 'selected') {
      await selectOption(user, 'expenses.article', /^Groceries$/);
    } else {
      await user.type(article, articleName);
    }
    await selectOption(user, 'expenses.currency', /^Old cash$/);
    const amount = dialog.getByRole('textbox', { name: 'expenses.amount' });
    await user.type(amount, '12');
    await user.tab();

    const saveMore = dialog.getByRole('button', { name: 'common.saveAndMore' });
    const save = dialog.getByRole('button', { name: 'common.save' });
    act(() => {
      fireEvent.click(saveMore);
      fireEvent.click(save);
    });

    await waitFor(() => expect(amount).toHaveFocus());
    expect(api.createTransaction).toHaveBeenCalledTimes(1);
    expect(onClose).not.toHaveBeenCalled();
    expect(article).toHaveValue(articleName);
    expect(amount).toHaveDisplayValue('');
    expect(dialog.getByLabelText('expenses.date')).toHaveValue(dayjs(initialDate).format(datePickerFormat()));

    await user.type(amount, '13');
    await user.click(save);
    await waitFor(() => expect(onClose).toHaveBeenCalledTimes(1));
    expect(api.createAccount).toHaveBeenCalledTimes(accountCreates);
    expect(api.createTransaction).toHaveBeenCalledTimes(2);
    [12, 13].forEach((value, index) => {
      expect(api.createTransaction).toHaveBeenNthCalledWith(index + 1, expect.objectContaining({
        date: `${initialDate}T00:00:00`, debitAccountId: 8, creditAccountId: articleId, amount: String(value),
      }));
    });
  });

  it('keeps profit values on failure and clears only the amount after a successful retry', async () => {
    const user = userEvent.setup();
    const onClose = vi.fn();
    vi.mocked(api.createTransaction).mockRejectedValueOnce(new Error('Save failed'));
    const dialog = renderModal(<ProfitFormModal open editing={null} accounts={accounts} initialDate={initialDate} onClose={onClose} />);
    await selectOption(user, 'profits.article', /^Salary$/);
    const amount = dialog.getByRole('textbox', { name: 'profits.amount' });
    await user.type(amount, '30');
    const saveMore = dialog.getByRole('button', { name: 'common.saveAndMore' });
    await user.click(saveMore);

    expect(await dialog.findByText('Save failed')).toBeVisible();
    expect(amount).toHaveDisplayValue('30');
    expect(api.createTransaction).toHaveBeenCalledTimes(1);
    await user.click(saveMore);

    await waitFor(() => expect(amount).toHaveFocus());
    expect(dialog.queryByText('Save failed')).not.toBeInTheDocument();
    expect(amount).toHaveDisplayValue('');
    expect(onClose).not.toHaveBeenCalled();
    await user.type(amount, '31');
    await user.click(dialog.getByRole('button', { name: 'common.save' }));
    await waitFor(() => expect(onClose).toHaveBeenCalledTimes(1));
    expect(api.createTransaction).toHaveBeenCalledTimes(3);
    expect(api.createTransaction).toHaveBeenNthCalledWith(3, expect.objectContaining({
      date: `${initialDate}T00:00:00`, debitAccountId: 3, creditAccountId: 1, amount: '31',
    }));
  });

  it.each([
    { Modal: ExpenseFormModal, scope: 'expenses', debitAccountId: 8, creditAccountId: 4 },
    { Modal: ProfitFormModal, scope: 'profits', debitAccountId: 3, creditAccountId: 8 },
  ])('preserves the saved date and currency for $scope edits', async ({ Modal, scope, debitAccountId, creditAccountId }) => {
    const user = userEvent.setup();
    const onClose = vi.fn();
    const editing = {
      id: 10, date: '2026-04-04T11:00:00', debitAccountId, creditAccountId,
      amount: 20, quantity: 1, comment: '', operationKind: OperationKind.None, counterpartyName: null,
    };
    const dialog = renderModal(<Modal open editing={editing} accounts={accounts} initialDate={initialDate} onClose={onClose} />);
    expect(dialog.getByLabelText(`${scope}.date`)).toHaveValue(dayjs(editing.date).format(datePickerFormat()));
    expect(dialog.queryByRole('button', { name: 'common.saveAndMore' })).not.toBeInTheDocument();
    await user.click(dialog.getByRole('button', { name: 'common.save' }));
    await waitFor(() => expect(onClose).toHaveBeenCalledTimes(1));
    expect(api.updateTransaction).toHaveBeenCalledTimes(1);
    expect(api.updateTransaction).toHaveBeenCalledWith({ ...editing, amount: '20' });
    expect(api.createTransaction).not.toHaveBeenCalled();
  });

  it('lists only 20.xx expense categories in the expense form', async () => {
    const user = userEvent.setup();
    const onClose = vi.fn();
    renderModal(<ExpenseFormModal open editing={null} accounts={accounts} initialDate={initialDate} onClose={onClose} />);
    await user.click(screen.getByRole('combobox', { name: 'expenses.group' }));

    expect(await screen.findByRole('option', { name: /^Food$/ })).toBeInTheDocument();
    expect(screen.queryByRole('option', { name: /^расходы$/ })).not.toBeInTheDocument();
    expect(screen.queryByRole('option', { name: /^Legacy$/ })).not.toBeInTheDocument();
  });

  it.each([
    { Modal: ExpenseFormModal, scope: 'expenses', selectLabel: 'expenses.group', option: /^Food$/,
      debitAccountId: 1, creditAccountId: 4 },
    { Modal: ProfitFormModal, scope: 'profits', selectLabel: 'profits.article', option: /^Salary$/,
      debitAccountId: 3, creditAccountId: 1 },
  ])('uses the active currency by default in $scope and validates amount expressions', async ({
    Modal, scope, selectLabel, option, debitAccountId, creditAccountId,
  }) => {
    const user = userEvent.setup();
    const onClose = vi.fn();
    const dialog = renderModal(
      <Modal open editing={null} accounts={accounts} initialDate={initialDate} onClose={onClose} />,
    );
    await selectOption(user, selectLabel, option);
    if (scope === 'expenses') {
      await user.type(dialog.getByRole('combobox', { name: 'expenses.article' }), 'Groceries');
    }
    const amount = dialog.getByRole('textbox', { name: `${scope}.amount` });
    const save = dialog.getByRole('button', { name: 'common.save' });

    await user.type(amount, '1/0');
    await user.click(save);
    expect(await dialog.findByText('transactions.amountInvalid')).toBeVisible();
    expect(api.createTransaction).not.toHaveBeenCalled();

    await user.clear(amount);
    await user.type(amount, '123*2');
    await user.click(save);
    await waitFor(() => expect(api.createTransaction).toHaveBeenCalledWith(expect.objectContaining({
      debitAccountId, creditAccountId, amount: '246',
    })));
  });

  it('preserves the exact edited amount without a Number round-trip', async () => {
    const user = userEvent.setup();
    const onClose = vi.fn();
    const editing = {
      id: 12, date: '2026-04-04T11:00:00', debitAccountId: 1, creditAccountId: 4,
      amount: 1000000000000, amountText: '1000000000000.0001',
      quantity: 1, comment: '', operationKind: OperationKind.None, counterpartyName: null,
    };
    const dialog = renderModal(
      <ExpenseFormModal open editing={editing} accounts={accounts} initialDate={initialDate} onClose={onClose} />,
    );
    const amount = dialog.getByRole('textbox', { name: 'expenses.amount' });
    expect(amount).toHaveValue(formatAmountInput('1000000000000.0001'));
    await user.click(dialog.getByRole('button', { name: 'common.save' }));
    await waitFor(() => expect(api.updateTransaction).toHaveBeenCalledWith(expect.objectContaining({
      amount: '1000000000000.0001',
    })));
  });

  it('keeps a legacy expense group visible when editing its article', async () => {
    const user = userEvent.setup();
    const onClose = vi.fn();
    const legacyArticle: Account = {
      ...defaultAccount, id: 7, code: '20.1', name: 'Old item', domain: AccountDomain.Expense, parentAccountId: 5,
    };
    const editing = {
      id: 11, date: '2026-04-04T11:00:00', debitAccountId: 1, creditAccountId: 7,
      amount: 20, quantity: 1, comment: '', operationKind: OperationKind.None, counterpartyName: null,
    };
    renderModal(
      <ExpenseFormModal open editing={editing} accounts={[...accounts, legacyArticle]} initialDate={initialDate} onClose={onClose} />,
    );
    await user.click(screen.getByRole('combobox', { name: 'expenses.group' }));

    expect(await screen.findByRole('option', { name: /^расходы$/ })).toBeInTheDocument();
  });
});
