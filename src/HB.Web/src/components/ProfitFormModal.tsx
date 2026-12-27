import { useEffect, useRef, useState } from 'react';
import { Alert, App, Button, DatePicker, Form, Modal, Select, Space } from 'antd';
import dayjs, { type Dayjs } from 'dayjs';
import { useTranslation } from 'react-i18next';
import { api } from '../api/endpoints';
import { getErrorMessage } from '../api/errors';
import { AccountDomain, AccountKind, OperationKind, type Account, type Transaction } from '../api/types';
import { useInvalidateLedger } from '../hooks/useInvalidateLedger';
import { isHiddenAccount } from '../utils/accountVisibility';
import { parseAmountExpression } from '../utils/amountExpression';
import { getActiveBaseCurrencyId } from '../utils/baseCurrency';
import { datePickerFormat, formatAmountInput, toLocalDateTime } from '../utils/format';
import { AmountExpressionInput } from './AmountExpressionInput';

interface ProfitFormModalProps {
  open: boolean;
  editing: Transaction | null;
  accounts: Account[];
  initialDate?: string;
  onClose: () => void;
}

interface ProfitFormValues {
  date: Dayjs;
  articleId: number;
  amount: string | null;
  currencyAccountId: number;
}

export function ProfitFormModal({ open, editing, accounts, initialDate, onClose }: ProfitFormModalProps) {
  const { t } = useTranslation();
  const { message } = App.useApp();
  const invalidate = useInvalidateLedger();
  const [form] = Form.useForm<ProfitFormValues>();
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const submitting = useRef(false);
  const focusAmount = useRef(false);
  const lastInit = useRef<string | null>(null);

  const articles = accounts
    .filter((a) => a.domain === AccountDomain.Profit && a.kind === AccountKind.Article && (editing || !isHiddenAccount(a)))
    .sort((a, b) => a.name.localeCompare(b.name));
  const currencyAccounts = accounts.filter(
    (a) => a.domain === AccountDomain.Currency && a.currencyCode && (editing || !isHiddenAccount(a)),
  );
  const activeCurrencyId = getActiveBaseCurrencyId(accounts);
  const defaultCurrencyId = currencyAccounts.find((a) => a.id === activeCurrencyId)?.id;

  useEffect(() => {
    const key = open ? (editing ? `edit:${editing.id}` : 'new') : null;
    if (key === lastInit.current) return;
    lastInit.current = key;
    if (!open) return;
    setError(null);
    if (editing) {
      form.setFieldsValue({
        date: dayjs(editing.date),
        articleId: editing.debitAccountId,
        amount: formatAmountInput(editing.amountText ?? editing.amount),
        currencyAccountId: editing.creditAccountId,
      });
    } else {
      form.resetFields();
      const date = dayjs(initialDate);
      form.setFieldsValue({
        date: date.format('YYYY-MM-DD') === initialDate ? date : dayjs(),
        currencyAccountId: defaultCurrencyId,
      });
    }
  }, [open, editing, initialDate, form, defaultCurrencyId]);

  useEffect(() => {
    if (saving || !focusAmount.current) return;
    focusAmount.current = false;
    if (open) form.focusField('amount');
  }, [saving, open, form]);

  const submit = async (saveMore: boolean) => {
    if (submitting.current) return;
    submitting.current = true;
    setSaving(true);
    setError(null);
    try {
      const values = await form.validateFields().catch(() => undefined);
      if (!values) return;
      const parsedAmount = parseAmountExpression(values.amount);
      if (!parsedAmount.ok) return;
      const amount = parsedAmount.value;
      if (editing) {
        await api.updateTransaction({
          ...editing,
          date: toLocalDateTime(values.date),
          debitAccountId: values.articleId,
          creditAccountId: values.currencyAccountId,
          amount,
          quantity: editing.quantity || 1,
          operationKind: OperationKind.None,
          comment: editing.comment ?? '',
          counterpartyName: editing.counterpartyName ?? null,
        });
        message.success(t('profits.updated'));
      } else {
        await api.createTransaction({
          date: toLocalDateTime(values.date),
          debitAccountId: values.articleId,
          creditAccountId: values.currencyAccountId,
          amount,
          quantity: 1,
          comment: '',
          operationKind: OperationKind.None,
          counterpartyName: null,
        });
        message.success(t('profits.created'));
      }
      await invalidate();
      if (saveMore && !editing) {
        form.setFieldValue('amount', '');
        focusAmount.current = true;
      } else {
        onClose();
      }
    } catch (err) {
      const detail = getErrorMessage(err);
      setError(detail);
      message.error(detail);
    } finally {
      submitting.current = false;
      setSaving(false);
    }
  };

  return (
    <Modal
      open={open}
      rootClassName="hb-ledger-modal"
      title={editing ? t('profits.edit') : t('profits.add')}
      mask={{ closable: !saving }}
      onCancel={() => {
        if (!submitting.current) onClose();
      }}
      footer={
        <Space>
          <Button onClick={onClose} disabled={saving}>
            {t('common.cancel')}
          </Button>
          {!editing && (
            <Button onClick={() => void submit(true)} loading={saving}>
              {t('common.saveAndMore')}
            </Button>
          )}
          <Button type="primary" onClick={() => void submit(false)} loading={saving}>
            {t('common.save')}
          </Button>
        </Space>
      }
    >
      {error && <Alert type="error" showIcon title={error} style={{ marginBottom: 16 }} />}
      <Form<ProfitFormValues> form={form} layout="vertical" disabled={saving}>
        <Form.Item
          name="date"
          label={t('profits.date')}
          rules={[{ required: true, message: t('transactions.dateRequired') }]}
        >
          <DatePicker format={datePickerFormat()} className="hb-full-width" />
        </Form.Item>
        <Form.Item
          name="articleId"
          label={t('profits.article')}
          rules={[{ required: true, message: t('profits.articleRequired') }]}
          extra={articles.length === 0 ? t('profits.noArticles') : undefined}
        >
          <Select
            showSearch
            optionFilterProp="label"
            options={articles.map((article) => ({
              value: article.id,
              label: article.name,
            }))}
          />
        </Form.Item>
        <Form.Item
          name="amount"
          label={t('profits.amount')}
          rules={[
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
          ]}
        >
          <AmountExpressionInput className="hb-full-width" />
        </Form.Item>
        <Form.Item
          name="currencyAccountId"
          label={t('profits.currency')}
          rules={[{ required: true, message: t('profits.currencyRequired') }]}
        >
          <Select
            showSearch
            optionFilterProp="label"
            options={currencyAccounts.map((account) => ({
              value: account.id,
              label: account.name,
            }))}
          />
        </Form.Item>
      </Form>
    </Modal>
  );
}
