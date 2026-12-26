import { useEffect, useRef, useState, type ComponentRef } from 'react';
import { Alert, App, Button, Col, DatePicker, Form, Modal, Row, Select, Space } from 'antd';
import { useQuery } from '@tanstack/react-query';
import dayjs, { type Dayjs } from 'dayjs';
import { useTranslation } from 'react-i18next';
import { api } from '../api/endpoints';
import { getErrorMessage } from '../api/errors';
import { operationKindKeys } from '../api/labels';
import { AccountDomain, AccountKind, OperationKind, type Account, type Transaction } from '../api/types';
import { useInvalidateLedger } from '../hooks/useInvalidateLedger';
import { parseAmountExpression } from '../utils/amountExpression';
import { datePickerFormat, formatAmountInput, toDateOnly, toLocalDateTime } from '../utils/format';
import { AmountExpressionInput } from './AmountExpressionInput';

const kinds = [OperationKind.Purchase, OperationKind.Sale, OperationKind.Conversion, OperationKind.Denomination] as const;
export type CurrencyOperationKind = (typeof kinds)[number];

// eslint-disable-next-line react-refresh/only-export-components -- Consumers use this guard to route edits to this modal.
export function isCurrencyOperationKind(kind: OperationKind): kind is CurrencyOperationKind {
  return kinds.some((candidate) => candidate === kind);
}

export interface CurrencyOperationModalProps {
  open: boolean;
  editing?: Transaction | null;
  initialDate?: string;
  accounts: Account[];
  baseAccountId?: number | null;
  onClose: () => void;
}

const codeOrder = new Intl.Collator('en', { numeric: true, sensitivity: 'base' });
const designation = (account?: Account) => account?.currencyCode?.trim().toUpperCase();
const isHidden = (account: Account) => account.name.trimStart().startsWith('.') || designation(account)?.startsWith('.');

export function CurrencyOperationModal({ open, editing, ...props }: CurrencyOperationModalProps) {
  if (!open || (editing && !isCurrencyOperationKind(editing.operationKind))) return null;
  return <CurrencyOperationEditor key={editing?.id ?? 'new'} editing={editing} {...props} />;
}

function CurrencyOperationEditor({ editing, initialDate, accounts, baseAccountId, onClose }: Omit<CurrencyOperationModalProps, 'open'>) {
  const { t } = useTranslation();
  const { message } = App.useApp();
  const invalidate = useInvalidateLedger();
  const [kind, setKind] = useState<CurrencyOperationKind>(
    editing && isCurrencyOperationKind(editing.operationKind) ? editing.operationKind : OperationKind.Purchase,
  );
  const originalSale = editing?.operationKind === OperationKind.Sale;
  const initialGive = originalSale
    ? (editing?.quantityText ?? editing?.quantity)
    : (editing?.amountText ?? editing?.amount);
  const initialReceive = originalSale
    ? (editing?.amountText ?? editing?.amount)
    : (editing?.quantityText ?? editing?.quantity);
  const [date, setDate] = useState<Dayjs | null>(() => {
    if (editing) return dayjs(editing.date);
    const parsed = dayjs(initialDate);
    return (parsed.isValid() && toDateOnly(parsed) === initialDate ? parsed : dayjs()).startOf('day');
  });
  const [sourceId, setSourceId] = useState(editing?.debitAccountId);
  const [destinationId, setDestinationId] = useState(editing?.creditAccountId);
  const [give, setGive] = useState<string | null>(initialGive == null ? null : formatAmountInput(initialGive));
  const [receive, setReceive] = useState<string | null>(initialReceive == null ? null : formatAmountInput(initialReceive));
  const [attempted, setAttempted] = useState(false);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const submitting = useRef(false);
  const giveInput = useRef<ComponentRef<typeof AmountExpressionInput>>(null);
  const refocusGive = useRef(false);
  const baseQuery = useQuery({ queryKey: ['base-currency'], queryFn: api.getBaseCurrency, enabled: baseAccountId === undefined });
  useEffect(() => {
    if (saving || !refocusGive.current) return;
    refocusGive.current = false;
    giveInput.current?.focus();
  }, [saving]);

  const currencies = accounts.filter((a) => a.domain === AccountDomain.Currency && a.kind === AccountKind.Article && designation(a));
  const accountById = (id?: number | null) => currencies.find((a) => a.id === id);
  const baseGroup = accounts.find((a) => a.code === '1');
  const baseAccounts = currencies.filter((a) => baseGroup && a.parentAccountId === baseGroup.id)
    .sort((a, b) => codeOrder.compare(a.code, b.code));
  const activeCode = baseQuery.data?.currency?.trim().toUpperCase();
  const activeBase = baseAccountId === undefined
    ? baseAccounts.slice().reverse().find((a) => activeCode && designation(a) === activeCode)
    : accountById(baseAccountId);
  const buy = kind === OperationKind.Purchase;
  const sale = kind === OperationKind.Sale;
  const denomination = kind === OperationKind.Denomination;
  const originalKind = editing?.operationKind === kind;
  const historicalBase = originalKind && (buy || sale);
  const base = historicalBase ? accountById(buy ? editing.debitAccountId : editing.creditAccountId) : activeBase;
  const foreign = currencies.filter((a) => a.id !== activeBase?.id && a.id !== base?.id && !baseAccounts.includes(a))
    .sort((a, b) => codeOrder.compare(a.currencyCode ?? '', b.currencyCode ?? ''));
  const foreignOptions = (originalId?: number) => foreign.filter((a) => !isHidden(a) || a.id === originalId);
  const giveOptions = foreignOptions(editing?.debitAccountId);
  const receiveOptions = foreignOptions(editing?.creditAccountId);
  const source = denomination
    ? originalKind ? baseAccounts.find((a) => a.id === editing.debitAccountId) : baseAccounts.at(-2)
    : buy ? base : giveOptions.find((a) => a.id === sourceId);
  const destination = denomination
    ? originalKind ? baseAccounts.find((a) => a.id === editing.creditAccountId) : baseAccounts.at(-1)
    : sale ? base : receiveOptions.find((a) => a.id === destinationId);
  const needsBase = (buy || sale) && !historicalBase && baseAccountId === undefined;
  const sameCurrency = source && destination && designation(source) === designation(destination);
  let pairError: string | null = null;
  if ((buy || sale) && !base) {
    if (needsBase && baseQuery.isPending) pairError = t('currency.loadingBase');
    else if (needsBase && baseQuery.isError) pairError = t('currency.baseLoadFailed');
    else pairError = t('currency.noBase');
  } else if (denomination && (!source || !destination || sameCurrency)) {
    pairError = t('currency.denominationRule');
  } else if (sameCurrency) {
    pairError = t('currency.currenciesMustDiffer');
  } else if (!denomination && ((!buy && !giveOptions.length) || (!sale && !receiveOptions.length))) {
    pairError = t('currency.noForeign');
  }
  const amountError = (text: string | null, isAttempted: boolean): string | undefined => {
    const parsed = parseAmountExpression(text);
    if (parsed.ok) return undefined;
    if (!isAttempted && (text === null || text.trim() === '')) return undefined;
    if (parsed.error === 'empty') return t('currency.amountRequired');
    if (parsed.error === 'positive') return t('currency.amountPositive');
    return t('currency.amountInvalid');
  };

  async function submit(keepOpen: boolean) {
    if (submitting.current) return;
    setAttempted(true);
    setError(null);
    const giveValue = parseAmountExpression(give);
    const receiveValue = parseAmountExpression(receive);
    if (pairError || !date?.isValid() || !source || !destination || !giveValue.ok || !receiveValue.ok) return;

    submitting.current = true;
    setSaving(true);
    const transaction = {
      date: toLocalDateTime(date),
      debitAccountId: source.id,
      creditAccountId: destination.id,
      amount: sale ? receiveValue.value : giveValue.value,
      quantity: sale ? giveValue.value : receiveValue.value,
      operationKind: kind,
      comment: editing?.comment ?? '',
      counterpartyName: editing?.counterpartyName ?? null,
    };
    try {
      if (editing) await api.updateTransaction({ ...transaction, id: editing.id });
      else await api.createTransaction(transaction);
      message.success(t('currency.saved'));
      void invalidate();
      if (keepOpen) {
        setGive(null);
        setReceive(null);
        setAttempted(false);
        refocusGive.current = true;
      } else {
        onClose();
      }
    } catch (err) {
      setError(getErrorMessage(err));
    } finally {
      submitting.current = false;
      setSaving(false);
    }
  }

  const options = (values: Account[]) => values.map((a) => ({ value: a.id, label: a.currencyCode?.trim() }));
  const accountControl = (giving: boolean) => {
    const account = giving ? source : destination;
    const fixed = denomination || (giving ? buy : sale);
    const fieldError = attempted && !fixed && !account ? t(giving ? 'currency.debitRequired' : 'currency.creditRequired') : undefined;
    return (
      <Form.Item label={t(giving ? 'currency.give' : 'currency.receive')} htmlFor={giving ? 'currency-give' : 'currency-receive'}
        validateStatus={fieldError ? 'error' : undefined} help={fieldError}>
        <Select<number>
          id={giving ? 'currency-give' : 'currency-receive'}
          disabled={fixed || saving}
          value={account?.id}
          placeholder={t('currency.selectCurrency')}
          showSearch={fixed ? false : { optionFilterProp: 'label' }}
          options={options(fixed ? account ? [account] : [] : giving ? giveOptions : receiveOptions)}
          onChange={giving ? setSourceId : setDestinationId}
        />
      </Form.Item>
    );
  };
  const amountControl = (giving: boolean) => {
    const value = giving ? give : receive;
    const fieldError = amountError(value, attempted);
    return (
      <Form.Item label={t(giving ? 'currency.giveAmount' : 'currency.receiveAmount')}
        htmlFor={giving ? 'currency-give-amount' : 'currency-receive-amount'}
        validateStatus={fieldError ? 'error' : undefined} help={fieldError}>
        <AmountExpressionInput
          id={giving ? 'currency-give-amount' : 'currency-receive-amount'}
          ref={giving ? giveInput : undefined}
          value={value}
          onChange={(next) => (giving ? setGive : setReceive)(next === '' ? null : next)}
          suffix={(giving ? source : destination)?.currencyCode}
          className="hb-full-width"
        />
      </Form.Item>
    );
  };

  const dateError = attempted && !date?.isValid() ? t('currency.dateRequired') : undefined;
  return (
    <Modal
      open
      rootClassName="hb-ledger-modal"
      width={600}
      title={t(editing ? 'currency.editOperation' : 'currency.addOperation')}
      mask={{ closable: !saving }}
      onCancel={() => { if (!submitting.current) onClose(); }}
      footer={(
        <Space wrap>
          <Button onClick={onClose} disabled={saving}>{t('common.cancel')}</Button>
          {!editing && <Button onClick={() => void submit(true)} disabled={saving || !!pairError}>{t('common.saveAndMore')}</Button>}
          <Button type="primary" htmlType="submit" form="currency-operation-form" loading={saving} disabled={!!pairError}>
            {t('common.save')}
          </Button>
        </Space>
      )}
    >
      <Form id="currency-operation-form" layout="vertical" disabled={saving} onFinish={() => void submit(false)}>
        <Row gutter={16}>
          <Col xs={24} sm={12}>
            <Form.Item label={t('currency.date')} htmlFor="currency-date" validateStatus={dateError ? 'error' : undefined} help={dateError}>
              <DatePicker id="currency-date" value={date} onChange={(value) => setDate(value)} format={datePickerFormat()} className="hb-full-width" />
            </Form.Item>
          </Col>
          <Col xs={24} sm={12}>
            <Form.Item label={t('currency.kind')} htmlFor="currency-kind">
              <Select<CurrencyOperationKind> id="currency-kind" value={kind} onChange={(next) => {
                const nextUsesSource = next === OperationKind.Sale || next === OperationKind.Conversion;
                const nextUsesDestination = next === OperationKind.Purchase || next === OperationKind.Conversion;
                setSourceId(nextUsesSource ? (buy ? destination?.id : source?.id) : undefined);
                setDestinationId(nextUsesDestination ? (sale ? source?.id : destination?.id) : undefined);
                setKind(next);
                setAttempted(false);
                setError(null);
              }} options={kinds.map((value) => ({ value, label: t(operationKindKeys[value]) }))} />
            </Form.Item>
          </Col>
        </Row>
        <Row gutter={16}>
          <Col xs={24} sm={12}>{accountControl(true)}{amountControl(true)}</Col>
          <Col xs={24} sm={12}>{accountControl(false)}{amountControl(false)}</Col>
        </Row>
        {pairError && <Alert showIcon type="info" title={pairError} style={{ marginBottom: 16 }} />}
        {error && <Alert showIcon type="error" title={error} />}
      </Form>
    </Modal>
  );
}
