import { useEffect, useMemo, useState } from 'react';
import {
  Alert,
  App,
  Button,
  Card,
  DatePicker,
  Dropdown,
  Form,
  Input,
  InputNumber,
  Modal,
  Popconfirm,
  Select,
  Space,
  Table,
  Tag,
  Typography,
} from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { DownOutlined, PlusOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import dayjs, { type Dayjs } from 'dayjs';
import { useTranslation } from 'react-i18next';
import { api } from '../api/endpoints';
import { getErrorMessage } from '../api/errors';
import { operationKindKeys, operationKindOptions } from '../api/labels';
import { OperationKind, type Transaction } from '../api/types';
import { PeriodRangePicker, type PeriodRange } from '../components/PeriodRangePicker';
import { CurrencyOperationModal, isCurrencyOperationKind } from '../components/CurrencyOperationModal';
import { GuidedOperationModal } from '../components/GuidedOperationModal';
import { MoneyText } from '../components/MoneyText';
import { useInvalidateLedger } from '../hooks/useInvalidateLedger';
import { parseAmountExpression } from '../utils/amountExpression';
import { accountLabelById, datePickerFormat, formatAmountInput, formatDate, toDateOnly, toLocalDateTime } from '../utils/format';
import { getGuidedOperationDomain, guidedOperationKinds } from '../utils/guidedOperations';

interface TransactionFormValues {
  date: Dayjs;
  debitAccountId: number;
  creditAccountId: number;
  amount: string;
  quantity: string;
  comment?: string;
  counterpartyName?: string;
}

function inPeriod(dateIso: string, start?: string, end?: string): boolean {
  const day = dateIso.slice(0, 10);
  if (start && day < start) return false;
  if (end && day > end) return false;
  return true;
}

type EntryMode = 'general' | 'currency' | 'deposits' | 'liabilities';

export function TransactionsPage({ domain }: { domain?: 'deposits' | 'liabilities' } = {}) {
  const { t } = useTranslation();
  const { message } = App.useApp();
  const invalidate = useInvalidateLedger();
  const [form] = Form.useForm<TransactionFormValues>();

  const [range, setRange] = useState<PeriodRange>(null);
  const [filterAccount, setFilterAccount] = useState<number | undefined>();
  const [filterKind, setFilterKind] = useState<OperationKind | undefined>();
  const [search, setSearch] = useState('');
  const [entryMode, setEntryMode] = useState<EntryMode | null>(null);
  const [editing, setEditing] = useState<Transaction | null>(null);
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);

  const accountsQuery = useQuery({ queryKey: ['accounts'], queryFn: api.getAccounts });
  const transactionsQuery = useQuery({
    queryKey: ['transactions'],
    queryFn: api.getTransactions,
  });
  const accounts = useMemo(() => accountsQuery.data ?? [], [accountsQuery.data]);
  const transactions = useMemo(() => transactionsQuery.data ?? [], [transactionsQuery.data]);

  const openEntry = (mode: EntryMode, transaction: Transaction | null = null) => {
    setEditing(transaction);
    setEntryMode(mode);
  };
  const closeEntry = () => setEntryMode(null);
  const genericOpen = entryMode === 'general';
  const guidedDomain = entryMode === 'deposits' || entryMode === 'liabilities' ? entryMode : undefined;
  const kindOptions = domain ? guidedOperationKinds[domain] : operationKindOptions;

  const start = range?.[0] ? toDateOnly(range[0]) : undefined;
  const end = range?.[1] ? toDateOnly(range[1]) : undefined;

  const accountOptions = useMemo(
    () => accounts.map((account) => ({ value: account.id, label: account.name })),
    [accounts],
  );

  const filtered = useMemo(() => {
    const needle = search.trim().toLowerCase();
    return transactions.filter((item) => {
      if (domain && getGuidedOperationDomain(item.operationKind) !== domain) return false;
      if (!inPeriod(item.date, start, end)) return false;
      if (filterAccount !== undefined && item.debitAccountId !== filterAccount && item.creditAccountId !== filterAccount) return false;
      if (filterKind !== undefined && item.operationKind !== filterKind) return false;
      if (needle) {
        const haystack = `${item.comment ?? ''} ${item.counterpartyName ?? ''}`.toLowerCase();
        if (!haystack.includes(needle)) return false;
      }
      return true;
    });
  }, [transactions, domain, start, end, filterAccount, filterKind, search]);

  useEffect(() => {
    if (!genericOpen) return;
    setFormError(null);
    if (editing) {
      form.setFieldsValue({
        date: dayjs(editing.date),
        debitAccountId: editing.debitAccountId,
        creditAccountId: editing.creditAccountId,
        amount: editing.amountText ?? formatAmountInput(editing.amount, 'en-US'),
        quantity: editing.quantityText ?? formatAmountInput(editing.quantity, 'en-US'),
        comment: editing.comment,
        counterpartyName: editing.counterpartyName ?? '',
      });
    } else {
      form.resetFields();
      form.setFieldsValue({ date: dayjs(), quantity: '1' });
    }
  }, [genericOpen, editing, form]);

  const submit = async (values: TransactionFormValues) => {
    setSaving(true);
    setFormError(null);
    const parsedAmount = parseAmountExpression(values.amount);
    if (!parsedAmount.ok) {
      setSaving(false);
      return;
    }
    const payload = {
      date: toLocalDateTime(values.date),
      debitAccountId: values.debitAccountId,
      creditAccountId: values.creditAccountId,
      amount: parsedAmount.value,
      quantity: values.quantity,
      operationKind: editing?.operationKind ?? OperationKind.None,
      comment: (values.comment ?? '').trim(),
      counterpartyName: (values.counterpartyName ?? '').trim() || null,
    };
    try {
      if (editing) {
        await api.updateTransaction({ id: editing.id, ...payload });
        message.success(t('transactions.updated'));
      } else {
        await api.createTransaction(payload);
        message.success(t('transactions.created'));
      }
      closeEntry();
      await invalidate();
    } catch (error) {
      setFormError(getErrorMessage(error));
    } finally {
      setSaving(false);
    }
  };

  const remove = async (transaction: Transaction) => {
    try {
      await api.deleteTransaction(transaction.id);
      message.success(t('transactions.deleted'));
      await invalidate();
    } catch (error) {
      message.error(getErrorMessage(error));
    }
  };

  const columns: ColumnsType<Transaction> = [
    {
      title: t('transactions.date'),
      dataIndex: 'date',
      key: 'date',
      width: 120,
      render: (value: string) => formatDate(value),
    },
    {
      title: t('transactions.debit'),
      dataIndex: 'debitAccountId',
      key: 'debit',
      render: (value: number) => accountLabelById(accounts, value),
    },
    {
      title: t('transactions.credit'),
      dataIndex: 'creditAccountId',
      key: 'credit',
      render: (value: number) => accountLabelById(accounts, value),
    },
    {
      title: t('transactions.amount'),
      dataIndex: 'amount',
      key: 'amount',
      align: 'right',
      render: (value: number) => <MoneyText value={value} />,
    },
    {
      title: t('transactions.quantity'),
      dataIndex: 'quantity',
      key: 'quantity',
      align: 'right',
    },
    {
      title: t('transactions.kind'),
      dataIndex: 'operationKind',
      key: 'kind',
      render: (value: OperationKind) => <Tag>{t(operationKindKeys[value] ?? operationKindKeys[OperationKind.None])}</Tag>,
    },
    { title: t('transactions.comment'), dataIndex: 'comment', key: 'comment', ellipsis: true },
    {
      title: t('transactions.counterparty'),
      dataIndex: 'counterpartyName',
      key: 'counterpartyName',
      ellipsis: true,
    },
    {
      title: t('common.actions'),
      key: 'actions',
      width: 170,
      render: (_, record) => (
        <Space size="small">
          <Button
            size="small"
            onClick={() => {
              const { operationKind } = record;
              openEntry(isCurrencyOperationKind(operationKind) ? 'currency' : getGuidedOperationDomain(operationKind) ?? 'general', record);
            }}
          >
            {t('common.edit')}
          </Button>
          <Popconfirm
            title={t('transactions.deleteConfirm', {
              date: formatDate(record.date),
              amount: record.amount,
            })}
            okText={t('common.delete')}
            cancelText={t('common.cancel')}
            onConfirm={() => remove(record)}
          >
            <Button size="small" danger>
              {t('common.delete')}
            </Button>
          </Popconfirm>
        </Space>
      ),
    },
  ];

  return (
    <div className="hb-page">
      <Typography.Title level={3} style={{ margin: 0 }}>
        {domain ? t(`nav.${domain}`) : t('transactions.title')}
      </Typography.Title>
      <Card>
        <div className="hb-toolbar" style={{ marginBottom: 16 }}>
          <Button
            type="primary"
            icon={<PlusOutlined />}
            disabled={!accountsQuery.isSuccess}
            onClick={() => openEntry(domain ?? 'general')}
          >
            {t(domain === 'deposits' ? 'guidedOperations.addDeposit' : domain === 'liabilities' ? 'guidedOperations.addLiability' : 'transactions.add')}
          </Button>
          {!domain && (
            <Dropdown trigger={['click']} menu={{
              items: [
                { key: 'currency', label: t('currency.addOperation'), onClick: () => openEntry('currency') },
                { key: 'deposits', label: t('guidedOperations.addDeposit'), onClick: () => openEntry('deposits') },
                { key: 'liabilities', label: t('guidedOperations.addLiability'), onClick: () => openEntry('liabilities') },
              ],
            }}>
              <Button icon={<DownOutlined />} disabled={!accountsQuery.isSuccess}>{t('transactions.addKind')}</Button>
            </Dropdown>
          )}
          <PeriodRangePicker value={range} onChange={setRange} ariaLabel={t('reports.period')} />
          <Select<number>
            allowClear
            showSearch
            optionFilterProp="label"
            placeholder={t('transactions.filterAccount')}
            value={filterAccount}
            onChange={setFilterAccount}
            style={{ width: 240 }}
            options={accountOptions}
          />
          <Select<OperationKind>
            allowClear
            placeholder={t('transactions.filterKind')}
            value={filterKind}
            onChange={setFilterKind}
            style={{ width: 200 }}
            options={kindOptions.map((value) => ({
              value,
              label: t(operationKindKeys[value]),
            }))}
          />
          <Input.Search
            allowClear
            placeholder={t('transactions.filterSearch')}
            value={search}
            onChange={(event) => setSearch(event.target.value)}
            style={{ width: 240 }}
          />
          <Button onClick={() => void invalidate()}>{t('common.refresh')}</Button>
        </div>
        {(accountsQuery.isError || transactionsQuery.isError) && (
          <Alert
            type="error"
            showIcon
            message={getErrorMessage(accountsQuery.error ?? transactionsQuery.error)}
            style={{ marginBottom: 16 }}
          />
        )}
        <Table<Transaction>
          rowKey="id"
          columns={columns}
          dataSource={filtered}
          loading={accountsQuery.isPending || transactionsQuery.isPending}
          pagination={{ pageSize: 20, showSizeChanger: false }}
          scroll={{ x: 1100 }}
          locale={{ emptyText: t('common.noData') }}
        />
      </Card>

      {entryMode === 'currency' && <CurrencyOperationModal open editing={editing} accounts={accounts} onClose={closeEntry} />}
      {guidedDomain && <GuidedOperationModal open domain={guidedDomain} editing={editing} accounts={accounts} onClose={closeEntry} />}
      <Modal
        open={genericOpen}
        title={editing ? t('transactions.edit') : t('transactions.add')}
        okText={t('common.save')}
        cancelText={t('common.cancel')}
        confirmLoading={saving}
        onOk={() => form.submit()}
        onCancel={() => {
          if (!saving) closeEntry();
        }}
        destroyOnHidden
        width={640}
      >
        {formError && <Alert type="error" showIcon message={formError} style={{ marginBottom: 16 }} />}
        <Form<TransactionFormValues> form={form} layout="vertical" onFinish={submit}>
          <Form.Item
            name="date"
            label={t('transactions.date')}
            rules={[{ required: true, message: t('transactions.dateRequired') }]}
          >
            <DatePicker format={datePickerFormat()} className="hb-full-width" />
          </Form.Item>
          <Form.Item
            name="debitAccountId"
            label={t('transactions.debit')}
            rules={[{ required: true, message: t('transactions.debitRequired') }]}
          >
            <Select showSearch optionFilterProp="label" options={accountOptions} />
          </Form.Item>
          <Form.Item
            name="creditAccountId"
            label={t('transactions.credit')}
            dependencies={['debitAccountId']}
            rules={[
              { required: true, message: t('transactions.creditRequired') },
              ({ getFieldValue }) => ({
                validator(_, value) {
                  if (!value || getFieldValue('debitAccountId') !== value) return Promise.resolve();
                  return Promise.reject(new Error(t('transactions.accountsMustDiffer')));
                },
              }),
            ]}
          >
            <Select showSearch optionFilterProp="label" options={accountOptions} />
          </Form.Item>
          <Form.Item
            name="amount"
            label={t('transactions.amount')}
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
            <InputNumber<string> stringMode min="0" precision={4} step={0.01} className="hb-full-width" />
          </Form.Item>
          <Form.Item
            name="quantity"
            label={t('transactions.quantity')}
            rules={[{ required: true, whitespace: true, message: t('transactions.quantityRequired') }]}
          >
            <InputNumber<string> stringMode precision={4} step={1} className="hb-full-width" />
          </Form.Item>
          <Form.Item name="comment" label={t('transactions.comment')}>
            <Input />
          </Form.Item>
          <Form.Item name="counterpartyName" label={t('transactions.counterparty')}>
            <Input />
          </Form.Item>
        </Form>
      </Modal>
    </div>
  );
}
