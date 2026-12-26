import dayjs, { type Dayjs } from 'dayjs';
import Decimal from 'decimal.js';
import { getFormatLocale } from '../i18n/language';
import { AccountDomain, AccountKind, type Account } from '../api/types';

const EXPENSE_KIND_PREFIX = '20.';

export function isExpenseKindCode(code: string | null | undefined): boolean {
  return !!code && code.toLowerCase().startsWith(EXPENSE_KIND_PREFIX);
}

export function isExpenseKindGroup(account: Account): boolean {
  return account.domain === AccountDomain.Expense
    && account.kind === AccountKind.Group
    && isExpenseKindCode(account.code);
}

export function toLocalDateTime(value: Dayjs): string {
  return value.format('YYYY-MM-DDTHH:mm:ss');
}

export function toDateOnly(value: Dayjs): string {
  return value.format('YYYY-MM-DD');
}

export function formatDate(isoDate: string, locale = getFormatLocale()): string {
  const parsed = dayjs(isoDate);
  if (!parsed.isValid()) return isoDate;
  try {
    return new Intl.DateTimeFormat(locale, {
      year: 'numeric',
      month: '2-digit',
      day: '2-digit',
    }).format(parsed.toDate());
  } catch {
    return parsed.format('YYYY-MM-DD');
  }
}

export function formatAmount(value: number, locale = getFormatLocale()): string {
  try {
    return new Intl.NumberFormat(locale, {
      minimumFractionDigits: 2,
      maximumFractionDigits: 4,
    }).format(value);
  } catch {
    return String(value);
  }
}

function decimalSeparator(locale: string): string {
  try {
    return new Intl.NumberFormat(locale).formatToParts(1.1)
      .find((part) => part.type === 'decimal')?.value ?? '.';
  } catch {
    return '.';
  }
}

export function formatAmountInput(value: number | string, locale = getFormatLocale()): string {
  try {
    const normalized = new Decimal(typeof value === 'string' ? value.trim().replace(',', '.') : value)
      .toDecimalPlaces(4, Decimal.ROUND_HALF_UP)
      .toFixed();
    const canonical = normalized.includes('.')
      ? normalized.replace(/0+$/, '').replace(/\.$/, '')
      : normalized;
    return canonical.replace('.', decimalSeparator(locale));
  } catch {
    return String(value);
  }
}

export function datePickerFormat(locale = getFormatLocale()): string {
  try {
    const parts = new Intl.DateTimeFormat(locale, {
      year: 'numeric',
      month: '2-digit',
      day: '2-digit',
    }).formatToParts(new Date(2026, 11, 22));
    return parts
      .map((part) => {
        if (part.type === 'year') return 'YYYY';
        if (part.type === 'month') return 'MM';
        if (part.type === 'day') return 'DD';
        return part.value;
      })
      .join('');
  } catch {
    return 'YYYY-MM-DD';
  }
}

export function nextArticleCode(accounts: Account[], group: Account): string {
  let max = 0;
  const prefix = `${group.code}.`;
  for (const account of accounts) {
    if (account.parentAccountId !== group.id) continue;
    if (!account.code.startsWith(prefix)) continue;
    const suffix = account.code.slice(prefix.length);
    if (/^\d+$/.test(suffix)) {
      const n = Number.parseInt(suffix, 10);
      if (n > max) max = n;
    }
  }
  let code: string;
  do {
    max += 1;
    code = `${prefix}${max}`;
  } while (accounts.some((a) => a.code.toLowerCase() === code.toLowerCase()));
  return code;
}

export function accountLabel(account: Account): string {
  return account.currencyCode
    ? `${account.code} — ${account.name} (${account.currencyCode})`
    : `${account.code} — ${account.name}`;
}

export function accountLabelById(accounts: Account[], id: number): string {
  const account = accounts.find((item) => item.id === id);
  return account ? accountLabel(account) : `#${id}`;
}

export function isInPeriod(dateIso: string, start?: string, end?: string): boolean {
  const day = dateIso.slice(0, 10);
  if (start && day < start) return false;
  if (end && day > end) return false;
  return true;
}
