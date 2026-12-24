import {
  AccountDomain,
  AccountKind,
  HbOlapConsolidationFunction,
  HbOlapDetailLevel,
  OperationKind,
} from './types';

export const accountKindKeys = {
  [AccountKind.Article]: 'enums.accountKind.article',
  [AccountKind.Group]: 'enums.accountKind.group',
} as const satisfies Record<AccountKind, string>;

export const accountDomainKeys = {
  [AccountDomain.None]: 'enums.accountDomain.none',
  [AccountDomain.Currency]: 'enums.accountDomain.currency',
  [AccountDomain.Expense]: 'enums.accountDomain.expense',
  [AccountDomain.Profit]: 'enums.accountDomain.profit',
  [AccountDomain.Deposit]: 'enums.accountDomain.deposit',
  [AccountDomain.Liability]: 'enums.accountDomain.liability',
} as const satisfies Record<AccountDomain, string>;

export const operationKindKeys = {
  [OperationKind.None]: 'enums.operationKind.none',
  [OperationKind.Purchase]: 'enums.operationKind.purchase',
  [OperationKind.Sale]: 'enums.operationKind.sale',
  [OperationKind.DepositTopUp]: 'enums.operationKind.depositTopUp',
  [OperationKind.DepositInterest]: 'enums.operationKind.depositInterest',
  [OperationKind.DepositWithdrawal]: 'enums.operationKind.depositWithdrawal',
  [OperationKind.Payable]: 'enums.operationKind.payable',
  [OperationKind.PayableRepayment]: 'enums.operationKind.payableRepayment',
  [OperationKind.Receivable]: 'enums.operationKind.receivable',
  [OperationKind.ReceivableRepayment]: 'enums.operationKind.receivableRepayment',
  [OperationKind.Conversion]: 'enums.operationKind.conversion',
  [OperationKind.Denomination]: 'enums.operationKind.denomination',
} as const satisfies Record<OperationKind, string>;

export const olapDetailLevelKeys = {
  [HbOlapDetailLevel.Year]: 'enums.olapDetailLevel.year',
  [HbOlapDetailLevel.Quarter]: 'enums.olapDetailLevel.quarter',
  [HbOlapDetailLevel.Month]: 'enums.olapDetailLevel.month',
} as const satisfies Record<HbOlapDetailLevel, string>;

export const consolidationKeys = {
  [HbOlapConsolidationFunction.Max]: 'enums.consolidation.max',
  [HbOlapConsolidationFunction.Min]: 'enums.consolidation.min',
  [HbOlapConsolidationFunction.Sum]: 'enums.consolidation.sum',
  [HbOlapConsolidationFunction.Avg]: 'enums.consolidation.avg',
  [HbOlapConsolidationFunction.Count]: 'enums.consolidation.count',
} as const satisfies Record<HbOlapConsolidationFunction, string>;

export const accountKindOptions = [AccountKind.Group, AccountKind.Article];
export const accountDomainOptions = [
  AccountDomain.None,
  AccountDomain.Currency,
  AccountDomain.Expense,
  AccountDomain.Profit,
  AccountDomain.Deposit,
  AccountDomain.Liability,
];
export const operationKindOptions = Object.values(OperationKind).filter(
  (value): value is OperationKind => typeof value === 'number',
);
