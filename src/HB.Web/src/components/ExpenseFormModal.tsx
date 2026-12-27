import { useEffect, useRef, useState } from 'react';
import { Alert, App, AutoComplete, Button, DatePicker, Form, Modal, Select, Space, Typography } from 'antd';
import dayjs, { type Dayjs } from 'dayjs';
import { useTranslation } from 'react-i18next';
import { api } from '../api/endpoints';
import { getErrorMessage } from '../api/errors';
import { AccountDomain, AccountKind, OperationKind, type Account, type Transaction } from '../api/types';
import { useInvalidateLedger } from '../hooks/useInvalidateLedger';
import { isHiddenAccount } from '../utils/accountVisibility';
import { parseAmountExpression } from '../utils/amountExpression';
import { getActiveBaseCurrencyId } from '../utils/baseCurrency';
import { datePickerFormat, formatAmountInput, isExpenseKindGroup, nextArticleCode, toLocalDateTime } from '../utils/format';
import { AmountExpressionInput } from './AmountExpressionInput';

interface ExpenseFormModalProps {
  open: boolean;
  editing: Transaction | null;
  accounts: Account[];
  initialDate?: string;
  onClose: () => void;
}

interface ExpenseFormValues {
  date: Dayjs;
  groupId: number;
  articleName: string;
  amount: string | null;
  currencyAccountId: number;
}

export function ExpenseFormModal({ open, editing, accounts, initialDate, onClose }: ExpenseFormModalProps) {
  const { t } = useTranslation();
  const { message } = App.useApp();
  const invalidate = useInvalidateLedger();
  const [form] = Form.useForm<ExpenseFormValues>();
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [createdArticles, setCreatedArticles] = useState<Account[]>([]);
  const submitting = useRef(false);
  const focusAmount = useRef(false);
  const lastInit = useRef<string | null>(null);
  const groupId = Form.useWatch('groupId', form);

  const editingGroupId = editing
    ? accounts.find((a) => a.id === editing.creditAccountId)?.parentAccountId ?? null
    : null;
  const groups = accounts
    .filter((a) => (isExpenseKindGroup(a) || a.id === editingGroupId) && (editing || !isHiddenAccount(a)))
    .sort((a, b) => a.name.localeCompare(b.name));
  const availableAccounts = [
    ...accounts,
    ...createdArticles.filter((article) => !accounts.some((a) => a.id === article.id)),
  ];
  const allArticles = availableAccounts.filter(
    (a) => a.domain === AccountDomain.Expense && a.kind === AccountKind.Article,
  );
  const articles = groupId
    ? allArticles.filter((a) => a.parentAccountId === groupId && (editing || !isHiddenAccount(a)))
      .sort((a, b) => a.name.localeCompare(b.name))
    : [];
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
    setCreatedArticles([]);
    if (editing) {
      const article = accounts.find((a) => a.id === editing.creditAccountId);
      form.setFieldsValue({
        date: dayjs(editing.date),
        groupId: article?.parentAccountId ?? undefined,
        articleName: article?.name ?? '',
        amount: formatAmountInput(editing.amountText ?? editing.amount),
        currencyAccountId: editing.debitAccountId,
      });
    } else {
      form.resetFields();
      const date = dayjs(initialDate);
      form.setFieldsValue({
        date: date.format('YYYY-MM-DD') === initialDate ? date : dayjs(),
        currencyAccountId: defaultCurrencyId,
      });
    }
  }, [open, editing, accounts, initialDate, form, defaultCurrencyId]);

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
    let createdArticle = false;
    try {
      const values = await form.validateFields().catch(() => undefined);
      if (!values) return;
      const parsedAmount = parseAmountExpression(values.amount);
      if (!parsedAmount.ok) return;
      const amount = parsedAmount.value;
      const group = groups.find((g) => g.id === values.groupId);
      if (!group) throw new Error(t('expenses.groupRequired'));
      const articleName = values.articleName.trim();
      let article = allArticles.find(
        (a) => a.parentAccountId === group.id && a.name.toLowerCase() === articleName.toLowerCase(),
      );
      if (!article) {
        const code = nextArticleCode(availableAccounts, group);
        const newId = await api.createAccount({
          code,
          name: articleName,
          description: '',
          kind: AccountKind.Article,
          domain: AccountDomain.Expense,
          parentAccountId: group.id,
          currencyCode: null,
        });
        const newArticle: Account = {
          id: newId,
          code,
          name: articleName,
          description: '',
          kind: AccountKind.Article,
          domain: AccountDomain.Expense,
          parentAccountId: group.id,
          currencyCode: null,
        };
        article = newArticle;
        createdArticle = true;
        setCreatedArticles((current) => [...current, newArticle]);
      }

      if (editing) {
        await api.updateTransaction({
          ...editing,
          date: toLocalDateTime(values.date),
          debitAccountId: values.currencyAccountId,
          creditAccountId: article.id,
          amount,
          quantity: editing.quantity || 1,
          operationKind: OperationKind.None,
          comment: editing.comment ?? '',
          counterpartyName: editing.counterpartyName ?? null,
        });
        message.success(t('expenses.updated'));
      } else {
        await api.createTransaction({
          date: toLocalDateTime(values.date),
          debitAccountId: values.currencyAccountId,
          creditAccountId: article.id,
          amount,
          quantity: 1,
          comment: '',
          operationKind: OperationKind.None,
          counterpartyName: null,
        });
        message.success(t('expenses.created'));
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
      if (createdArticle) void invalidate();
    } finally {
      submitting.current = false;
      setSaving(false);
    }
  };

  return (
    <Modal
      open={open}
      rootClassName="hb-ledger-modal"
      title={editing ? t('expenses.edit') : t('expenses.add')}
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
      <Form<ExpenseFormValues> form={form} layout="vertical" disabled={saving}>
        <Form.Item
          name="date"
          label={t('expenses.date')}
          rules={[{ required: true, message: t('transactions.dateRequired') }]}
        >
          <DatePicker format={datePickerFormat()} className="hb-full-width" />
        </Form.Item>
        <Form.Item
          name="groupId"
          label={t('expenses.group')}
          rules={[{ required: true, message: t('expenses.groupRequired') }]}
        >
          <Select
            showSearch
            optionFilterProp="label"
            onChange={() => form.setFieldValue('articleName', '')}
            options={groups.map((group) => ({ value: group.id, label: group.name }))}
          />
        </Form.Item>
        <Form.Item
          name="articleName"
          label={t('expenses.article')}
          rules={[{ required: true, whitespace: true, message: t('expenses.articleRequired') }]}
          extra={
            groupId && articles.length === 0 ? (
              <Typography.Text type="secondary">{t('expenses.noArticles')}</Typography.Text>
            ) : undefined
          }
        >
          <AutoComplete
            options={articles.map((article) => ({ value: article.name }))}
            placeholder={t('expenses.article')}
          />
        </Form.Item>
        <Form.Item
          name="amount"
          label={t('expenses.amount')}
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
          label={t('expenses.currency')}
          rules={[{ required: true, message: t('expenses.currencyRequired') }]}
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
