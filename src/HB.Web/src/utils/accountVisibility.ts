import type { Account } from '../api/types';

export function isHiddenAccount(account: Account): boolean {
  return account.name.trimStart().startsWith('.') || account.currencyCode?.trimStart().startsWith('.') === true;
}
