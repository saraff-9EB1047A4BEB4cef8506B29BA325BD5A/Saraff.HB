import '@testing-library/jest-dom/vitest';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { App, ConfigProvider } from 'antd';
import dayjs from 'dayjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { api } from '../api/endpoints';
import { AccountDomain, AccountKind, OperationKind, type Account } from '../api/types';
import { datePickerFormat, formatAmountInput } from '../utils/format';
import { CurrencyOperationModal, isCurrencyOperationKind, type CurrencyOperationModalProps } from './CurrencyOperationModal';

vi.mock('react-i18next', async (importOriginal) => ({
  ...await importOriginal<typeof import('react-i18next')>(),
  useTranslation: () => ({ t: (key: string) => key }),
}));
vi.mock('../api/endpoints', () => ({
  api: { createTransaction: vi.fn(), updateTransaction: vi.fn(), getBaseCurrency: vi.fn() },
}));

const defaults = { description: '', kind: AccountKind.Article, domain: AccountDomain.Currency, parentAccountId: null };
const accounts: Account[] = [
  { ...defaults, id: 1, code: '1', name: 'Base', kind: AccountKind.Group, currencyCode: null },
  { ...defaults, id: 3, code: '1.10', name: 'Current money', parentAccountId: 1, currencyCode: 'BYN' },
  { ...defaults, id: 2, code: '1.2', name: 'Old money', parentAccountId: 1, currencyCode: 'BYR' },
  { ...defaults, id: 6, code: '1.1', name: 'Older money', parentAccountId: 1, currencyCode: 'RUR' },
  { ...defaults, id: 4, code: '2', name: 'US Dollar', currencyCode: 'USD' },
  { ...defaults, id: 5, code: '3', name: 'Euro', currencyCode: 'EUR' },
  { ...defaults, id: 7, code: '4', name: '.Hidden', currencyCode: 'CAD' },
  { ...defaults, id: 8, code: '5', name: 'Currency group', currencyCode: 'JPY', kind: AccountKind.Group },
  { ...defaults, id: 9, code: '6', name: 'Hidden by currency code', currencyCode: ' .CHF' },
];

function renderModal(props: Partial<CurrencyOperationModalProps> = {}) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <ConfigProvider virtual={false} theme={{ token: { motion: false } }}>
        <App><CurrencyOperationModal open accounts={accounts} onClose={vi.fn()} {...props} /></App>
      </ConfigProvider>
    </QueryClientProvider>,
  );
}

const select = (name: string) => screen.getByRole('combobox', { name });
const amount = (giving: boolean) => screen.getByRole('textbox', { name: giving ? 'currency.giveAmount' : 'currency.receiveAmount' });
const save = () => screen.getByRole('button', { name: 'common.save' });

async function choose(user: ReturnType<typeof userEvent.setup>, name: string, option: string) {
  await user.click(select(name));
  await user.click(await screen.findByRole('option', { name: option }));
}

function enterAmounts(give: string, receive: string) {
  fireEvent.change(amount(true), { target: { value: give } });
  fireEvent.change(amount(false), { target: { value: receive } });
}

describe('currency operation modal', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    vi.mocked(api.getBaseCurrency).mockResolvedValue({ currency: 'BYN' });
    vi.mocked(api.createTransaction).mockResolvedValue(10);
    vi.mocked(api.updateTransaction).mockResolvedValue(10);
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

  it('fixes the purchase source to the active base, offers designations only and validates both amounts', async () => {
    const user = userEvent.setup();
    renderModal();
    expect(screen.queryByLabelText('currency.comment')).not.toBeInTheDocument();
    expect(await screen.findByTitle('BYN')).toBeInTheDocument();
    expect(select('currency.give')).toBeDisabled();
    await user.click(select('currency.receive'));
    expect(screen.getAllByRole('option').map((option) => option.textContent)).toEqual(['EUR', 'USD']);
    await user.click(screen.getByRole('option', { name: 'USD' }));
    enterAmounts('25', '0');
    await user.click(save());
    expect(screen.getByText('currency.amountPositive')).toBeVisible();
    expect(api.createTransaction).not.toHaveBeenCalled();
    enterAmounts('25', '10');
    await user.click(save());
    await waitFor(() => expect(api.createTransaction).toHaveBeenCalledWith(expect.objectContaining({
      operationKind: OperationKind.Purchase, debitAccountId: 3, creditAccountId: 4, amount: '25', quantity: '10', comment: '',
    })));
  });

  it('preserves a historical sale date, comment, fixed base and amount mapping when editing', async () => {
    const user = userEvent.setup();
    const editing = {
      id: 10, date: '2021-08-21T14:30:00', operationKind: OperationKind.Sale,
      debitAccountId: 4, creditAccountId: 2, amount: 25, quantity: 10,
      comment: '  original  ', counterpartyName: 'counterparty',
    };
    renderModal({ editing, baseAccountId: 3, initialDate: '2026-03-19' });
    expect(screen.queryByLabelText('currency.comment')).not.toBeInTheDocument();
    expect(select('currency.receive')).toBeDisabled();
    expect(amount(true)).toHaveValue(formatAmountInput(10));
    expect(amount(false)).toHaveValue(formatAmountInput(25));
    await user.click(save());
    await waitFor(() => expect(api.updateTransaction).toHaveBeenCalledWith({
      ...editing, amount: '25', quantity: '10',
    }));
    expect(api.createTransaction).not.toHaveBeenCalled();
  });

  it('defaults the sale destination to the current base currency', async () => {
    const user = userEvent.setup();
    renderModal();
    await choose(user, 'currency.kind', 'enums.operationKind.sale');
    expect(select('currency.receive')).toBeDisabled();
    await choose(user, 'currency.give', 'USD');
    enterAmounts('10', '25');
    await user.click(save());
    await waitFor(() => expect(api.createTransaction).toHaveBeenCalledWith(expect.objectContaining({
      operationKind: OperationKind.Sale, debitAccountId: 4, creditAccountId: 3,
    })));
  });

  it('requires different foreign currencies for conversion', async () => {
    const user = userEvent.setup();
    renderModal({ baseAccountId: null });
    await choose(user, 'currency.kind', 'enums.operationKind.conversion');
    await choose(user, 'currency.give', 'USD');
    await choose(user, 'currency.receive', 'USD');
    expect(screen.getByText('currency.currenciesMustDiffer')).toBeVisible();
    expect(save()).toBeDisabled();
    await choose(user, 'currency.receive', 'EUR');
    enterAmounts('50', '45');
    await user.click(save());
    await waitFor(() => expect(api.createTransaction).toHaveBeenCalledWith(expect.objectContaining({
      operationKind: OperationKind.Conversion, debitAccountId: 4, creditAccountId: 5, amount: '50', quantity: '45',
    })));
  });

  it('fixes a denomination to the last two naturally ordered base accounts', async () => {
    const user = userEvent.setup();
    renderModal({ baseAccountId: 3 });
    await choose(user, 'currency.kind', 'enums.operationKind.denomination');
    expect(select('currency.give')).toBeDisabled();
    expect(select('currency.receive')).toBeDisabled();
    enterAmounts('10000', '1');
    await user.click(save());
    await waitFor(() => expect(api.createTransaction).toHaveBeenCalledWith(expect.objectContaining({
      operationKind: OperationKind.Denomination, debitAccountId: 2, creditAccountId: 3, amount: '10000', quantity: '1',
    })));
  });

  it('preserves the original denomination pair when a newer base exists', async () => {
    const user = userEvent.setup();
    const editing = {
      id: 11, date: '2021-08-22T00:00:00', operationKind: OperationKind.Denomination,
      debitAccountId: 6, creditAccountId: 2, amount: 10000, quantity: 1,
      comment: '', counterpartyName: null,
    };
    renderModal({ editing, baseAccountId: 3 });
    await user.click(save());
    await waitFor(() => expect(api.updateTransaction).toHaveBeenCalledWith({
      ...editing, amount: '10000', quantity: '1',
    }));
  });

  it('keeps the initialized date and selected currencies while clearing and refocusing amounts on repeat', async () => {
    const user = userEvent.setup();
    const onClose = vi.fn();
    const initialDate = '2024-02-29';
    renderModal({ baseAccountId: 3, initialDate, onClose });
    expect(screen.getByLabelText('currency.date')).toHaveValue(dayjs(initialDate).format(datePickerFormat()));
    await choose(user, 'currency.receive', 'USD');
    enterAmounts('25', '10');
    await user.click(screen.getByRole('button', { name: 'common.saveAndMore' }));
    await waitFor(() => expect(amount(true)).toHaveFocus());
    expect(api.createTransaction).toHaveBeenNthCalledWith(1, expect.objectContaining({ date: `${initialDate}T00:00:00` }));
    expect(amount(true)).toHaveValue('');
    expect(amount(false)).toHaveValue('');
    expect(onClose).not.toHaveBeenCalled();
    enterAmounts('50', '20');
    await user.click(save());
    await waitFor(() => expect(api.createTransaction).toHaveBeenNthCalledWith(2, expect.objectContaining({
      date: `${initialDate}T00:00:00`, debitAccountId: 3, creditAccountId: 4, amount: '50', quantity: '20',
    })));
  });

  it('evaluates expressions in both amounts and rejects invalid ones', async () => {
    const user = userEvent.setup();
    renderModal({ baseAccountId: 3 });
    await choose(user, 'currency.receive', 'USD');
    enterAmounts('100*2', '10+5-3');
    await user.click(save());
    await waitFor(() => expect(api.createTransaction).toHaveBeenCalledWith(expect.objectContaining({
      amount: '200', quantity: '12',
    })));

    vi.mocked(api.createTransaction).mockClear();
    enterAmounts('1/0', '10');
    expect(screen.getByText('currency.amountInvalid')).toBeVisible();
    await user.click(save());
    await waitFor(() => expect(api.createTransaction).not.toHaveBeenCalled());

    enterAmounts('25', '0');
    await user.click(save());
    expect(screen.getByText('currency.amountPositive')).toBeVisible();
  });

  it.each([undefined, 'not-a-date', '2026-3-19', '2026-02-29', '2026-03-19T00:00:00'])('defaults to today for initialDate %s', (initialDate) => {
    renderModal({ baseAccountId: 3, initialDate });
    expect(screen.getByLabelText('currency.date')).toHaveValue(dayjs().format(datePickerFormat()));
  });

  it('rejects transaction types outside the specialized form', () => {
    expect(isCurrencyOperationKind(OperationKind.DepositTopUp)).toBe(false);
    expect(isCurrencyOperationKind(OperationKind.None)).toBe(false);
    expect(isCurrencyOperationKind(OperationKind.Denomination)).toBe(true);
  });
});
