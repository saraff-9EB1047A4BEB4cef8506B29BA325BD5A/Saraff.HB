// Contract mirrors src/HB.Domain and src/HB.Contracts (JSON is camelCase, enums are numeric).
export enum AccountKind {
  Article = 0,
  Group = 1,
}

export enum AccountDomain {
  None = 0,
  Currency = 1,
  Expense = 2,
  Profit = 3,
  Deposit = 4,
  Liability = 5,
}

export enum OperationKind {
  None = 0,
  Purchase = 1,
  Sale = 2,
  DepositTopUp = 3,
  DepositInterest = 4,
  DepositWithdrawal = 5,
  Payable = 6,
  PayableRepayment = 7,
  Receivable = 8,
  ReceivableRepayment = 9,
  Conversion = 10,
  Denomination = 11,
}

export enum HbOlapDetailLevel {
  Year = 1,
  Quarter = 2,
  Month = 3,
}

export enum HbOlapConsolidationFunction {
  Max = 1,
  Min = 2,
  Sum = 3,
  Avg = 4,
  Count = 5,
}

export interface Account {
  id: number;
  code: string;
  name: string;
  description: string;
  kind: AccountKind;
  parentAccountId: number | null;
  domain: AccountDomain;
  currencyCode: string | null;
}

export interface Transaction {
  id: number;
  date: string;
  debitAccountId: number;
  creditAccountId: number;
  amount: number;
  quantity: number;
  amountText?: string;
  quantityText?: string;
  comment: string;
  operationKind: OperationKind;
  counterpartyName: string | null;
}

export type TransactionPayload = Omit<
  Transaction,
  'id' | 'amount' | 'quantity' | 'amountText' | 'quantityText'
> & {
  id?: number;
  amount: number | string;
  quantity: number | string;
};

export interface ReportNode {
  path: string;
  name: string;
  sum: number | null;
  hasChildren: boolean;
}

export interface OlapRow {
  rowHeaders: string[];
  columnHeaders: string[];
  pageHeaders: string[];
  value: number;
}

export interface OlapExport {
  rowFields: string[];
  columnFields: string[];
  pageFields: string[];
  rows: OlapRow[];
}

export interface OlapResult extends OlapExport {
  code: string;
  dimensionName: string;
  detailLevel: HbOlapDetailLevel;
  dataField: string;
  consolidationFunction: HbOlapConsolidationFunction;
}

export interface CurrencyBalance {
  currency: string;
  amount: number;
}

export interface LoginResponse {
  token: string;
  refreshToken: string;
  roles: string[];
  tablespaces: string[];
}

export interface TokenPair {
  token: string;
  refreshToken: string;
}

export interface HealthResponse {
  status: string;
  version: string;
}

export interface BaseCurrencyResponse {
  currency: string;
}

export interface AdminSubject {
  id: number;
  name: string;
}

export interface AdminMembership {
  id: number;
  groupId: number;
  subjectId: number;
}

export interface AdminTablespace {
  id: number;
  name: string;
  connectionString: string | null;
}

export interface AdminAcl {
  id: number;
  subjectId: number;
  objectId: number;
  permissions: number;
}
