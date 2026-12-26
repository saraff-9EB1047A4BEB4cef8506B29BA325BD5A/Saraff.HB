import '../test/setup';
import { describe, expect, it } from 'vitest';
import dayjs from 'dayjs';
import i18n from '../i18n';
import { AccountDomain, AccountKind, type Account } from '../api/types';
import {
  datePickerFormat,
  formatAmount,
  formatDate,
  isExpenseKindCode,
  isExpenseKindGroup,
  isInPeriod,
  nextArticleCode,
  toDateOnly,
  toLocalDateTime,
} from './format';

function account(partial: Partial<Account> & Pick<Account, 'id' | 'code'>): Account {
  return {
    name: partial.code,
    description: '',
    kind: AccountKind.Article,
    parentAccountId: null,
    domain: AccountDomain.Expense,
    currencyCode: null,
    ...partial,
  };
}

describe('expense kind accounts', () => {
  it('accepts only 20.xx codes', () => {
    expect(isExpenseKindCode('20.10')).toBe(true);
    expect(isExpenseKindCode('20.10.1')).toBe(true);
    expect(isExpenseKindCode('20')).toBe(false);
    expect(isExpenseKindCode('21.1')).toBe(false);
    expect(isExpenseKindCode('G1')).toBe(false);
    expect(isExpenseKindCode(null)).toBe(false);
  });

  it('requires an expense group account', () => {
    expect(isExpenseKindGroup(account({ id: 1, code: '20.10', kind: AccountKind.Group }))).toBe(true);
    expect(isExpenseKindGroup(account({ id: 2, code: '20.10', kind: AccountKind.Article }))).toBe(false);
    expect(isExpenseKindGroup(account({ id: 3, code: '20', kind: AccountKind.Group }))).toBe(false);
  });
});

describe('nextArticleCode', () => {
  it('mirrors ExpenseAccountCodes.NextArticleCode', () => {
    const group = account({ id: 10, code: '10', kind: AccountKind.Group });
    const accounts: Account[] = [
      group,
      account({ id: 11, code: '10.1', parentAccountId: 10 }),
      account({ id: 12, code: '10.3', parentAccountId: 10 }),
      account({ id: 13, code: '10.abc', parentAccountId: 10 }),
      account({ id: 14, code: '11.9', parentAccountId: 99 }),
      account({ id: 15, code: '10.2.1', parentAccountId: 10 }),
    ];
    expect(nextArticleCode(accounts, group)).toBe('10.4');
  });

  it('starts from 1 and skips existing codes case-insensitively', () => {
    const group = account({ id: 1, code: '20', kind: AccountKind.Group });
    expect(nextArticleCode([group], group)).toBe('20.1');

    const accounts = [
      group,
      account({ id: 2, code: '20.1', parentAccountId: 1 }),
      account({ id: 3, code: '20.01', parentAccountId: 1 }),
    ];
    expect(nextArticleCode(accounts, group)).toBe('20.2');
  });
});

describe('formatting helpers', () => {
  it('serializes dates without UTC shift', () => {
    const value = dayjs('2026-12-22');
    expect(toDateOnly(value)).toBe('2026-12-22');
    expect(toLocalDateTime(value)).toBe('2026-12-22T00:00:00');
    expect(formatDate('2026-12-22')).toContain('2026');
    expect(datePickerFormat()).toMatch(/YYYY|MM|DD/);
  });

  it('formats amounts according to the browser locale, independent of UI language', async () => {
    const expected = new Intl.NumberFormat(navigator.language, {
      minimumFractionDigits: 2,
      maximumFractionDigits: 4,
    }).format(1234.5);
    expect(formatAmount(1234.5)).toBe(expected);
    await i18n.changeLanguage('en');
    expect(formatAmount(1234.5)).toBe(expected);
    await i18n.changeLanguage('ru');
    expect(formatAmount(1234.5)).toBe(expected);
  });

  it('filters dates within a period inclusively', () => {
    expect(isInPeriod('2026-12-22T00:00:00', '2026-12-01', '2026-12-31')).toBe(true);
    expect(isInPeriod('2026-12-31T23:59:59', '2026-12-01', '2026-12-31')).toBe(true);
    expect(isInPeriod('2026-11-30T23:59:59', '2026-12-01', '2026-12-31')).toBe(false);
    expect(isInPeriod('2027-01-01T00:00:00', '2026-12-01', '2026-12-31')).toBe(false);
    expect(isInPeriod('2027-01-01T00:00:00')).toBe(true);
  });
});
