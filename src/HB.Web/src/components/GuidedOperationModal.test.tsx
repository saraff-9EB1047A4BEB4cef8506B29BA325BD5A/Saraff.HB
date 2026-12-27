import '@testing-library/jest-dom/vitest';
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App, ConfigProvider } from 'antd';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { api } from '../api/endpoints';
import { AccountDomain, AccountKind, OperationKind, type Account, type Transaction } from '../api/types';
import { getGuidedAccountChoices, getGuidedAccountIds, getGuidedOperationDomain, toGuidedTransaction } from '../utils/guidedOperations';
import { GuidedOperationModal, type GuidedOperationModalProps } from './GuidedOperationModal';

vi.mock('react-i18next', async (importOriginal) => ({
  ...await importOriginal<typeof import('react-i18next')>(),
  useTranslation: () => ({ t: (key: string) => key }),
}));
vi.mock('../hooks/useInvalidateLedger', () => ({ useInvalidateLedger: () => async () => {} }));
vi.mock('../api/endpoints', () => ({ api: { createTransaction: vi.fn(), updateTransaction: vi.fn() } }));

const account = (id: number, domain: AccountDomain, code: string, name: string, props?: Partial<Account>): Account => ({
  id, domain, code, name, description: '', kind: AccountKind.Article, parentAccountId: null, currencyCode: null, ...props,
});
const cash = account(1, AccountDomain.Currency, '1.1', 'Cash', { currencyCode: 'USD' });
const deposit = account(2, AccountDomain.Deposit, '5.1', 'Savings');
const receivable = account(3, AccountDomain.Liability, '6.1', 'Alice');
const payable = account(4, AccountDomain.Liability, '7.1', 'Bob');
const hiddenDeposit = account(5, AccountDomain.Deposit, '5.2', '.Hidden');
const hiddenCurrency = account(6, AccountDomain.Currency, '1.2', 'Hidden currency', { currencyCode: ' .H' });
const invalidAccounts = [
  account(10, AccountDomain.Currency, '1.3', 'No currency', { currencyCode: ' ' }),
  account(11, AccountDomain.Currency, '1.4', 'Currency group', { kind: AccountKind.Group, currencyCode: 'EUR' }),
  account(12, AccountDomain.Deposit, '5', 'Deposits group', { kind: AccountKind.Group }),
  account(13, AccountDomain.Liability, '6.2', 'Liability group', { kind: AccountKind.Group }),
  account(14, AccountDomain.Liability, '60.1', 'Wrong liability prefix'),
  account(15, AccountDomain.Expense, '6.3', 'Wrong domain'),
  account(18, AccountDomain.Liability, '6.4', ' .Hidden receivable'),
  account(19, AccountDomain.Liability, '7.2', '.Hidden payable'),
];
const accounts = [cash, deposit, receivable, payable, hiddenDeposit, hiddenCurrency, ...invalidAccounts];
const baseGroup = account(16, AccountDomain.Currency, '1', 'Base', { kind: AccountKind.Group });
const activeBase = account(17, AccountDomain.Currency, '1.10', 'Current cash', { currencyCode: 'BYN', parentAccountId: baseGroup.id });
const modalAccounts = [baseGroup, activeBase, ...accounts.map((entry) => entry === cash ? { ...cash, parentAccountId: baseGroup.id } : entry)];
const initialDate = '2026-03-19';
const date = `${initialDate}T00:00:00`;
const original: Transaction = {
  id: 20, date: '2026-01-03T11:00:00', debitAccountId: receivable.id, creditAccountId: cash.id,
  amount: 25, quantity: 0, operationKind: OperationKind.ReceivableRepayment, comment: 'Keep', counterpartyName: 'Old name',
};

describe('guided operation rules', () => {
  it.each([
    [OperationKind.DepositTopUp, deposit, cash, deposit, 'deposits'],
    [OperationKind.DepositWithdrawal, deposit, deposit, cash, 'deposits'],
    [OperationKind.DepositInterest, deposit, cash, deposit, 'deposits'],
    [OperationKind.Receivable, receivable, cash, receivable, 'liabilities'],
    [OperationKind.ReceivableRepayment, receivable, receivable, cash, 'liabilities'],
    [OperationKind.Payable, payable, payable, cash, 'liabilities'],
    [OperationKind.PayableRepayment, payable, cash, payable, 'liabilities'],
  ] as const)('maps kind %s in both directions', (kind, article, debit, credit, domain) => {
    expect(getGuidedOperationDomain(kind)).toBe(domain);
    const tx = toGuidedTransaction(date, kind, article, cash, 27, original);
    expect(tx).toEqual({
      date, operationKind: kind, debitAccountId: debit.id, creditAccountId: credit.id, amount: 27,
      quantity: domain === 'deposits' ? 1 : 0, comment: 'Keep', counterpartyName: article.name,
    });
    expect(getGuidedAccountIds({ ...tx, id: 20 }, kind)).toEqual({ articleId: article.id, currencyId: cash.id });
    expect(toGuidedTransaction(date, kind, article, cash, 27)).toMatchObject({ quantity: 1, comment: '' });
  });

  it('filters by article, domain, liability role and visibility, keeping eligible hidden edit accounts', () => {
    expect(getGuidedOperationDomain(OperationKind.Sale)).toBeUndefined();
    expect(getGuidedAccountChoices(accounts, OperationKind.DepositTopUp)).toMatchObject({ articles: [deposit], currencies: [cash] });
    expect(getGuidedAccountChoices(accounts, OperationKind.Receivable).articles).toEqual([receivable]);
    expect(getGuidedAccountChoices(accounts, OperationKind.Payable).articles).toEqual([payable]);
    expect(getGuidedAccountChoices(accounts, OperationKind.DepositTopUp, {
      ...original, operationKind: OperationKind.DepositWithdrawal,
      debitAccountId: hiddenDeposit.id, creditAccountId: hiddenCurrency.id,
    })).toMatchObject({ articleId: hiddenDeposit.id, currencyId: hiddenCurrency.id });
  });

  it('matches a missing liability article by name only within the right role and does not replace missing currency', () => {
    const old = { ...original, debitAccountId: -1, creditAccountId: -2, counterpartyName: 'ALICE' };
    expect(getGuidedAccountChoices(accounts, OperationKind.ReceivableRepayment, old)).toMatchObject({ articleId: receivable.id, currencyId: undefined });
    expect(getGuidedAccountChoices(accounts, OperationKind.ReceivableRepayment, { ...old, counterpartyName: payable.name }).articleId).toBeUndefined();
  });

  it('does not select a foreign currency when there is no base account', () => {
    expect(getGuidedAccountChoices(accounts, OperationKind.DepositTopUp).currencyId).toBeUndefined();
  });
});

describe('guided operation modal', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    vi.mocked(api.createTransaction).mockResolvedValue(21);
    vi.mocked(api.updateTransaction).mockResolvedValue(20);
    vi.stubGlobal('ResizeObserver', class {
      observe() {}
      unobserve() {}
      disconnect() {}
    });
  });
  afterEach(() => vi.unstubAllGlobals());

  function show(props: Partial<GuidedOperationModalProps> = {}) {
    const onClose = vi.fn();
    render(<ConfigProvider virtual={false} theme={{ token: { motion: false } }}><App>
      <GuidedOperationModal open domain="deposits" accounts={modalAccounts} initialDate={initialDate} onClose={onClose} {...props} />
    </App></ConfigProvider>);
    return { onClose, dialog: within(screen.getByRole('dialog')) };
  }

  it('saves a deposit twice without resetting the date or selections and prevents a duplicate request', async () => {
    const user = userEvent.setup();
    const { dialog, onClose } = show({ initialKind: OperationKind.DepositInterest });
    const article = dialog.getByRole('combobox', { name: 'guidedOperations.deposit' });
    await user.click(article);
    expect(await screen.findAllByRole('option')).toHaveLength(1);
    await user.click(screen.getByRole('option', { name: 'Savings' }));

    const amount = dialog.getByRole('textbox', { name: 'transactions.amount' });
    await user.type(amount, '12');
    await user.tab();
    const save = dialog.getByRole('button', { name: 'common.save' });
    act(() => {
      fireEvent.click(dialog.getByRole('button', { name: 'common.saveAndMore' }));
      fireEvent.click(save);
    });
    await waitFor(() => expect(article).toHaveFocus());
    expect(amount).toHaveDisplayValue('');
    expect(onClose).not.toHaveBeenCalled();
    expect(api.createTransaction).toHaveBeenCalledTimes(1);

    await user.type(amount, '13');
    await user.click(save);
    await waitFor(() => expect(onClose).toHaveBeenCalledTimes(1));
    expect(api.createTransaction).toHaveBeenCalledTimes(2);
    for (const [index, value] of [12, 13].entries()) {
      expect(api.createTransaction).toHaveBeenNthCalledWith(index + 1, {
        date, operationKind: OperationKind.DepositInterest, debitAccountId: activeBase.id, creditAccountId: deposit.id,
        amount: String(value), quantity: 1, counterpartyName: deposit.name, comment: '',
      });
    }
  });

  it('replaces an incompatible counterparty on kind change and retains the draft on error', async () => {
    const user = userEvent.setup();
    const { dialog, onClose } = show({ domain: 'liabilities' });
    vi.mocked(api.createTransaction).mockRejectedValueOnce(new Error('Could not save'));
    await user.click(dialog.getByRole('combobox', { name: 'transactions.kind' }));
    await user.click(await screen.findByRole('option', { name: 'enums.operationKind.payable' }));
    await user.click(dialog.getByRole('combobox', { name: 'transactions.counterparty' }));
    expect(await screen.findAllByRole('option')).toHaveLength(1);
    await user.click(screen.getByRole('option', { name: 'Bob' }));
    const amount = dialog.getByRole('textbox', { name: 'transactions.amount' });
    await user.type(amount, '18');
    const more = dialog.getByRole('button', { name: 'common.saveAndMore' });
    await user.click(more);
    expect(await dialog.findByText('Could not save')).toBeVisible();
    expect(amount).toHaveDisplayValue('18');
    await user.click(more);
    await waitFor(() => expect(amount).toHaveFocus());
    expect(amount).toHaveDisplayValue('');
    expect(onClose).not.toHaveBeenCalled();
    expect(api.createTransaction).toHaveBeenNthCalledWith(2, expect.objectContaining({
      operationKind: OperationKind.Payable, debitAccountId: payable.id, creditAccountId: activeBase.id, amount: '18',
    }));
  });

  it.each([
    { domain: 'deposits' as const, kind: OperationKind.DepositTopUp, article: 'Savings',
      debitAccountId: activeBase.id, creditAccountId: deposit.id, amount: 63 },
    { domain: 'liabilities' as const, kind: OperationKind.Receivable, article: 'Alice',
      debitAccountId: activeBase.id, creditAccountId: receivable.id, amount: 30 },
  ])('uses the active currency by default in $domain and validates amount expressions', async ({
    domain, kind, article, debitAccountId, creditAccountId, amount,
  }) => {
    const user = userEvent.setup();
    const { dialog } = show({ domain, initialKind: kind });
    await user.click(dialog.getByRole('combobox', { name: domain === 'deposits' ? 'guidedOperations.deposit' : 'transactions.counterparty' }));
    await user.click(await screen.findByRole('option', { name: article }));
    const input = dialog.getByRole('textbox', { name: 'transactions.amount' });
    const save = dialog.getByRole('button', { name: 'common.save' });

    await user.type(input, '1/0');
    await user.click(save);
    expect(await dialog.findByText('transactions.amountInvalid')).toBeVisible();
    expect(api.createTransaction).not.toHaveBeenCalled();

    await user.clear(input);
    await user.type(input, domain === 'deposits' ? '12+56-5' : '(10+5)*2');
    await user.click(save);
    await waitFor(() => expect(api.createTransaction).toHaveBeenCalledWith(expect.objectContaining({
      operationKind: kind, debitAccountId, creditAccountId, amount: String(amount),
    })));
  });

  it('edits a liability with its original day, kind, comment and zero quantity', async () => {
    const user = userEvent.setup();
    const { dialog, onClose } = show({ domain: 'liabilities', editing: original });
    expect(dialog.getByRole('combobox', { name: 'transactions.kind' })).toBeDisabled();
    expect(dialog.queryByRole('button', { name: 'common.saveAndMore' })).not.toBeInTheDocument();
    await user.click(dialog.getByRole('button', { name: 'common.save' }));
    await waitFor(() => expect(onClose).toHaveBeenCalledTimes(1));
    expect(api.updateTransaction).toHaveBeenCalledWith({
      ...original, amount: '25', date: '2026-01-03T00:00:00', counterpartyName: receivable.name,
    });
    expect(api.createTransaction).not.toHaveBeenCalled();
  });
});
