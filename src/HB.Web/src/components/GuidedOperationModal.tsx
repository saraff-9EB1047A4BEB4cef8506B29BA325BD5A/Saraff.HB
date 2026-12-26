import { useEffect, useRef, useState } from 'react';
import { Alert, App, Button, DatePicker, Form, Modal, Select, Space } from 'antd';
import dayjs, { type Dayjs } from 'dayjs';
import { useTranslation } from 'react-i18next';
import { api } from '../api/endpoints';
import { getErrorMessage } from '../api/errors';
import { operationKindKeys } from '../api/labels';
import type { Account, OperationKind, Transaction } from '../api/types';
import { useInvalidateLedger } from '../hooks/useInvalidateLedger';
import { parseAmountExpression } from '../utils/amountExpression';
import { datePickerFormat, formatAmountInput, toLocalDateTime } from '../utils/format';
import { AmountExpressionInput } from './AmountExpressionInput';
import {
  getGuidedAccountChoices, guidedOperationKinds, toGuidedTransaction,
  type GuidedOperationDomain, type GuidedOperationKind,
} from '../utils/guidedOperations';

export interface GuidedOperationModalProps {
  open: boolean;
  domain: GuidedOperationDomain;
  accounts: Account[];
  editing?: Transaction | null;
  initialDate?: string;
  initialKind?: OperationKind;
  onClose: () => void;
}

interface GuidedValues {
  date: Dayjs;
  kind: GuidedOperationKind;
  articleId?: number;
  currencyId?: number;
  amount?: string | null;
}

export function GuidedOperationModal({ open, ...props }: GuidedOperationModalProps) {
  if (!open) return null;
  return <GuidedOperationEditor key={`${props.domain}:${props.editing?.id ?? 'new'}`} {...props} />;
}

function GuidedOperationEditor({ domain, accounts, editing, initialDate, initialKind, onClose }: Omit<GuidedOperationModalProps, 'open'>) {
  const { t, i18n } = useTranslation();
  const { message } = App.useApp();
  const invalidate = useInvalidateLedger();
  const [form] = Form.useForm<GuidedValues>();
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const submitting = useRef(false);
  const focusNext = useRef(false);
  const deposits = domain === 'deposits';
  const kinds = guidedOperationKinds[domain];
  const startKind = kinds.find((kind) => kind === (editing?.operationKind ?? initialKind)) ?? kinds[0];
  const kind = Form.useWatch('kind', form) ?? startKind;
  const accountChoices = (value: GuidedOperationKind) => getGuidedAccountChoices(accounts, value, editing, i18n?.resolvedLanguage);
  const { articles, currencies, articleId, currencyId } = accountChoices(kind);
  const date = dayjs(editing ? editing.date.slice(0, 10) : initialDate);
  const articleRequired = deposits ? t('guidedOperations.depositRequired') : t('guidedOperations.counterpartyRequired');

  useEffect(() => {
    if (saving || !focusNext.current) return;
    focusNext.current = false;
    form.focusField(deposits ? 'articleId' : 'amount');
  }, [saving, deposits, form]);

  async function submit(saveMore: boolean, validated?: GuidedValues) {
    if (submitting.current) return;
    submitting.current = true;
    setSaving(true);
    setError(null);
    try {
      const values = validated ?? await form.validateFields().catch(() => undefined);
      if (!values) return;
      const parsedAmount = parseAmountExpression(values.amount);
      if (!parsedAmount.ok) return;
      const choices = accountChoices(values.kind);
      const article = choices.articles.find((account) => account.id === values.articleId);
      const currency = choices.currencies.find((account) => account.id === values.currencyId);
      if (!article || !currency) {
        form.setFields([
          { name: 'articleId', errors: article ? [] : [articleRequired] },
          { name: 'currencyId', errors: currency ? [] : [t('guidedOperations.currencyRequired')] },
        ]);
        return;
      }
      const transaction = toGuidedTransaction(toLocalDateTime(values.date.startOf('day')), values.kind, article, currency, parsedAmount.value, editing);
      if (editing) await api.updateTransaction({ ...transaction, id: editing.id });
      else await api.createTransaction(transaction);
      message.success(t(editing ? 'transactions.updated' : 'transactions.created'));
      await invalidate();
      if (saveMore && !editing) {
        form.setFieldValue('amount', '');
        focusNext.current = true;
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

  const articleField = (
    <Form.Item name="articleId" label={t(deposits ? 'guidedOperations.deposit' : 'transactions.counterparty')}
      rules={[{ required: true, message: articleRequired }]}
      extra={!articles.length ? t(deposits ? 'guidedOperations.noDeposits' : 'guidedOperations.noCounterparties') : undefined}
    >
      <Select showSearch={{ optionFilterProp: 'label' }} options={articles.map((account) => ({ value: account.id, label: account.name }))} />
    </Form.Item>
  );
  const kindField = (
    <Form.Item name="kind" label={t('transactions.kind')}>
      <Select disabled={saving || (!deposits && !!editing)} options={kinds.map((value) => ({ value, label: t(operationKindKeys[value]) }))} />
    </Form.Item>
  );

  return (
    <Modal
      open
      rootClassName="hb-ledger-modal"
      title={t(deposits
        ? (editing ? 'guidedOperations.editDeposit' : 'guidedOperations.addDeposit')
        : (editing ? 'guidedOperations.editLiability' : 'guidedOperations.addLiability'))}
      mask={{ closable: !saving }}
      onCancel={() => { if (!submitting.current) onClose(); }}
      footer={(
        <Space wrap>
          <Button onClick={() => { if (!submitting.current) onClose(); }} disabled={saving}>{t('common.cancel')}</Button>
          {!editing && <Button onClick={() => void submit(true)} loading={saving}>{t('common.saveAndMore')}</Button>}
          <Button type="primary" onClick={() => void submit(false)} loading={saving}>{t('common.save')}</Button>
        </Space>
      )}
    >
      {error && <Alert type="error" showIcon title={error} style={{ marginBottom: 16 }} />}
      <Form<GuidedValues>
        form={form}
        layout="vertical"
        disabled={saving}
        initialValues={{
          date: editing || date.format('YYYY-MM-DD') === initialDate ? date : dayjs(),
          kind: startKind,
          articleId,
          currencyId,
          amount: editing ? formatAmountInput(editing.amountText ?? editing.amount) : undefined,
        }}
        onFinish={(values) => void submit(false, values)}
        onValuesChange={(changed) => {
          if (changed.kind === undefined || deposits) return;
          const next = accountChoices(changed.kind);
          if (!next.articles.some((account) => account.id === form.getFieldValue('articleId'))) {
            form.setFieldValue('articleId', next.articleId);
          }
        }}
      >
        <Form.Item name="date" label={t('transactions.date')} rules={[{ required: true, message: t('transactions.dateRequired') }]}>
          <DatePicker className="hb-full-width" format={datePickerFormat()} />
        </Form.Item>
        {deposits ? articleField : kindField}
        {deposits ? kindField : articleField}
        <Form.Item name="amount" label={t('transactions.amount')} rules={[
          { required: true, whitespace: true, message: t('transactions.amountRequired') },
          {
            validator(_, value) {
              if (value === null || value === undefined || String(value).trim() === '') return Promise.resolve();
              const parsed = parseAmountExpression(String(value));
              if (parsed.ok) return Promise.resolve();
              return Promise.reject(new Error(t(parsed.error === 'positive'
                ? 'transactions.amountPositive' : 'transactions.amountInvalid')));
            },
          },
        ]}>
          <AmountExpressionInput className="hb-full-width" />
        </Form.Item>
        <Form.Item name="currencyId" label={t('guidedOperations.currency')}
          rules={[{ required: true, message: t('guidedOperations.currencyRequired') }]}
          extra={!currencies.length ? t('guidedOperations.noCurrencies') : undefined}
        >
          <Select showSearch={{ optionFilterProp: 'label' }} options={currencies.map((account) => ({ value: account.id, label: account.currencyCode }))} />
        </Form.Item>
      </Form>
    </Modal>
  );
}
