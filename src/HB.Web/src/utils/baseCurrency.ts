import { AccountDomain, AccountKind, type Account } from '../api/types';

const codeOrder = new Intl.Collator('en', { numeric: true, sensitivity: 'base' });

export function getActiveBaseCurrencyId(accounts: Account[]): number | undefined {
  const baseGroup = accounts.find((account) => account.code === '1');
  if (!baseGroup) return undefined;

  // Match BaseCurrencyService: the last direct subaccount of account 1 in natural code order.
  const active = accounts.filter((account) => account.parentAccountId === baseGroup.id)
    .sort((a, b) => codeOrder.compare(a.code, b.code)).at(-1);
  return active?.domain === AccountDomain.Currency && active.kind === AccountKind.Article && active.currencyCode?.trim()
    ? active.id : undefined;
}
