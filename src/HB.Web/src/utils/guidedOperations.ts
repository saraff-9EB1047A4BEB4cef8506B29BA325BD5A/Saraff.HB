import { AccountDomain, AccountKind, OperationKind, type Account, type Transaction, type TransactionPayload } from '../api/types';
import { isHiddenAccount } from './accountVisibility';
import { getActiveBaseCurrencyId } from './baseCurrency';

export const guidedOperationKinds = {
  deposits: [OperationKind.DepositTopUp, OperationKind.DepositWithdrawal, OperationKind.DepositInterest],
  liabilities: [OperationKind.Receivable, OperationKind.ReceivableRepayment, OperationKind.Payable, OperationKind.PayableRepayment],
} as const;

export type GuidedOperationDomain = keyof typeof guidedOperationKinds;
export type GuidedOperationKind = (typeof guidedOperationKinds)[GuidedOperationDomain][number];

export function getGuidedOperationDomain(kind: OperationKind): GuidedOperationDomain | undefined {
  if (guidedOperationKinds.deposits.some((value) => value === kind)) return 'deposits';
  if (guidedOperationKinds.liabilities.some((value) => value === kind)) return 'liabilities';
  return undefined;
}

const rules = {
  [OperationKind.DepositTopUp]: { currencyDebit: true },
  [OperationKind.DepositWithdrawal]: { currencyDebit: false },
  // The domain credits interest without debiting the currency balance; the ID identifies its currency.
  [OperationKind.DepositInterest]: { currencyDebit: true },
  [OperationKind.Receivable]: { currencyDebit: true, prefix: '6.' },
  [OperationKind.ReceivableRepayment]: { currencyDebit: false, prefix: '6.' },
  [OperationKind.Payable]: { currencyDebit: false, prefix: '7.' },
  [OperationKind.PayableRepayment]: { currencyDebit: true, prefix: '7.' },
} satisfies Record<GuidedOperationKind, { currencyDebit: boolean; prefix?: string }>;

export function getGuidedAccountIds(
  transaction: { debitAccountId: number; creditAccountId: number; id?: number },
  kind: GuidedOperationKind,
) {
  const { debitAccountId, creditAccountId } = transaction;
  return rules[kind].currencyDebit
    ? { articleId: creditAccountId, currencyId: debitAccountId }
    : { articleId: debitAccountId, currencyId: creditAccountId };
}

export function getGuidedAccountChoices(accounts: Account[], kind: GuidedOperationKind, editing?: Transaction | null, locale?: string) {
  const originalKind = editing && getGuidedOperationDomain(editing.operationKind) === getGuidedOperationDomain(kind)
    ? editing.operationKind as GuidedOperationKind : undefined;
  const original = editing && originalKind !== undefined ? getGuidedAccountIds(editing, originalKind) : undefined;
  const rule = rules[kind];
  const prefix = 'prefix' in rule ? rule.prefix : undefined;
  const articles = accounts.filter((account) => account.kind === AccountKind.Article
    && (prefix ? account.domain === AccountDomain.Liability && account.code.startsWith(prefix)
      : account.domain === AccountDomain.Deposit)
    && (account.id === original?.articleId || !isHiddenAccount(account)))
    .sort((a, b) => a.name.localeCompare(b.name, locale, { sensitivity: 'base' }));
  const currencies = accounts.filter((account) => account.kind === AccountKind.Article
    && account.domain === AccountDomain.Currency && account.currencyCode?.trim()
    && (account.id === original?.currencyId || !isHiddenAccount(account)))
    .sort((a, b) => a.code < b.code ? -1 : a.code > b.code ? 1 : 0);
  const fallbackName = prefix ? editing?.counterpartyName?.toLowerCase() : undefined;
  const currencyId = original ? original.currencyId : getActiveBaseCurrencyId(accounts);

  return {
    articles,
    currencies,
    articleId: original
      ? articles.find((account) => account.id === original.articleId)?.id
        ?? (fallbackName ? articles.find((account) => account.name.toLowerCase() === fallbackName)?.id : undefined)
      : articles[0]?.id,
    currencyId: currencies.find((account) => account.id === currencyId)?.id,
  };
}

export function toGuidedTransaction(
  date: string, operationKind: GuidedOperationKind, article: Account, currency: Account, amount: number | string,
  editing?: Transaction | null,
): TransactionPayload {
  const rule = rules[operationKind];
  return {
    date,
    operationKind,
    debitAccountId: rule.currencyDebit ? currency.id : article.id,
    creditAccountId: rule.currencyDebit ? article.id : currency.id,
    amount,
    quantity: 'prefix' in rule ? (editing?.quantity ?? 1) : 1,
    counterpartyName: article.name,
    comment: editing?.comment ?? '',
  };
}
