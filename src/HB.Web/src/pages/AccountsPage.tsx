import { useEffect, useMemo, useState } from 'react';
import {
  Alert,
  App,
  Button,
  Card,
  Form,
  Input,
  Modal,
  Popconfirm,
  Select,
  Space,
  Table,
  Tag,
  Typography,
} from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { PlusOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../api/endpoints';
import { getErrorMessage } from '../api/errors';
import {
  accountDomainKeys,
  accountDomainOptions,
  accountKindKeys,
  accountKindOptions,
} from '../api/labels';
import { AccountDomain, AccountKind, type Account } from '../api/types';
import { useInvalidateLedger } from '../hooks/useInvalidateLedger';
import { accountLabel, isExpenseKindGroup } from '../utils/format';

interface AccountRow extends Account {
  children?: AccountRow[];
}

interface AccountFormValues {
  code: string;
  name: string;
  description?: string;
  kind: AccountKind;
  domain: AccountDomain;
  parentAccountId?: number;
  currencyCode?: string;
}

function buildTree(accounts: Account[]): AccountRow[] {
  const map = new Map<number, AccountRow>();
  for (const account of accounts) {
    map.set(account.id, { ...account });
  }
  const roots: AccountRow[] = [];
  for (const row of map.values()) {
    const parent = row.parentAccountId != null ? map.get(row.parentAccountId) : undefined;
    if (parent && parent.id !== row.id) {
      parent.children = [...(parent.children ?? []), row];
    } else {
      roots.push(row);
    }
  }
  return roots;
}

export function AccountsPage() {
  const { t } = useTranslation();
  const { message } = App.useApp();
  const invalidate = useInvalidateLedger();
  const [form] = Form.useForm<AccountFormValues>();
  const [mergeForm] = Form.useForm<{ destinationId: number }>();
  const [moveForm] = Form.useForm<{ groupId: number }>();
  const selectedKind = Form.useWatch('kind', form);
  const selectedDomain = Form.useWatch('domain', form);

  const [filterKind, setFilterKind] = useState<AccountKind | undefined>();
  const [filterDomain, setFilterDomain] = useState<AccountDomain | undefined>();
  const [modalOpen, setModalOpen] = useState(false);
  const [editing, setEditing] = useState<Account | null>(null);
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);
  const [mergeSource, setMergeSource] = useState<Account | null>(null);
  const [moveSource, setMoveSource] = useState<Account | null>(null);

  const query = useQuery({ queryKey: ['accounts'], queryFn: api.getAccounts });
  const accounts = useMemo(() => query.data ?? [], [query.data]);

  const rows = useMemo(() => {
    const filtered = accounts.filter(
      (account) =>
        (filterKind === undefined || account.kind === filterKind) &&
        (filterDomain === undefined || account.domain === filterDomain),
    );
    return buildTree(filtered);
  }, [accounts, filterKind, filterDomain]);

  useEffect(() => {
    if (!modalOpen) return;
    setFormError(null);
    if (editing) {
      form.setFieldsValue({
        code: editing.code,
        name: editing.name,
        description: editing.description,
        kind: editing.kind,
        domain: editing.domain,
        parentAccountId: editing.parentAccountId ?? undefined,
        currencyCode: editing.currencyCode ?? '',
      });
    } else {
      form.resetFields();
      form.setFieldsValue({ kind: AccountKind.Article, domain: AccountDomain.None });
    }
  }, [modalOpen, editing, form]);

  const invalidateAll = async () => {
    await invalidate();
  };

  const submitAccount = async (values: AccountFormValues) => {
    setSaving(true);
    setFormError(null);
    const payload = {
      code: values.code.trim(),
      name: values.name.trim(),
      description: (values.description ?? '').trim(),
      kind: values.kind,
      domain: values.domain,
      parentAccountId: values.parentAccountId ?? null,
      currencyCode: (values.currencyCode ?? '').trim() || null,
    };
    try {
      if (editing) {
        await api.updateAccount({ ...editing, ...payload });
        message.success(t('accounts.updated'));
      } else {
        await api.createAccount(payload);
        message.success(t('accounts.created'));
      }
      setModalOpen(false);
      await invalidateAll();
    } catch (error) {
      setFormError(getErrorMessage(error));
    } finally {
      setSaving(false);
    }
  };

  const deleteAccount = async (account: Account) => {
    try {
      await api.deleteAccount(account.id);
      message.success(t('accounts.deleted'));
      await invalidateAll();
    } catch (error) {
      message.error(getErrorMessage(error));
    }
  };

  const submitMerge = async (values: { destinationId: number }) => {
    if (!mergeSource) return;
    setSaving(true);
    try {
      await api.mergeAccount(mergeSource.id, values.destinationId);
      message.success(t('accounts.merged'));
      setMergeSource(null);
      mergeForm.resetFields();
      await invalidateAll();
    } catch (error) {
      message.error(getErrorMessage(error));
    } finally {
      setSaving(false);
    }
  };

  const submitMove = async (values: { groupId: number }) => {
    if (!moveSource) return;
    setSaving(true);
    try {
      await api.moveAccount(moveSource.id, values.groupId);
      message.success(t('accounts.moved'));
      setMoveSource(null);
      moveForm.resetFields();
      await invalidateAll();
    } catch (error) {
      message.error(getErrorMessage(error));
    } finally {
      setSaving(false);
    }
  };

  const expenseArticles = accounts.filter(
    (a) => a.domain === AccountDomain.Expense && a.kind === AccountKind.Article,
  );
  const expenseGroups = accounts.filter(
    (a) => a.domain === AccountDomain.Expense && a.kind === AccountKind.Group,
  );

  const columns: ColumnsType<AccountRow> = [
    { title: t('accounts.code'), dataIndex: 'code', key: 'code', width: 140 },
    { title: t('accounts.name'), dataIndex: 'name', key: 'name' },
    { title: t('accounts.description'), dataIndex: 'description', key: 'description' },
    {
      title: t('accounts.kind'),
      dataIndex: 'kind',
      key: 'kind',
      width: 120,
      render: (value: AccountKind) => <Tag>{t(accountKindKeys[value])}</Tag>,
    },
    {
      title: t('accounts.domain'),
      dataIndex: 'domain',
      key: 'domain',
      width: 140,
      render: (value: AccountDomain) => <Tag>{t(accountDomainKeys[value])}</Tag>,
    },
    { title: t('accounts.currencyCode'), dataIndex: 'currencyCode', key: 'currencyCode', width: 120 },
    {
      title: t('common.actions'),
      key: 'actions',
      width: 260,
      render: (_, record) => (
        <Space size="small" wrap>
          <Button
            size="small"
            onClick={() => {
              setEditing(record);
              setModalOpen(true);
            }}
          >
            {t('common.edit')}
          </Button>
          <Popconfirm
            title={t('accounts.deleteConfirm', { name: record.name })}
            okText={t('common.delete')}
            cancelText={t('common.cancel')}
            onConfirm={() => deleteAccount(record)}
          >
            <Button size="small" danger>
              {t('common.delete')}
            </Button>
          </Popconfirm>
          {record.domain === AccountDomain.Expense && record.kind === AccountKind.Article ? (
            <>
              <Button
                size="small"
                onClick={() => {
                  setMergeSource(record);
                  mergeForm.resetFields();
                }}
              >
                {t('accounts.merge')}
              </Button>
              <Button
                size="small"
                onClick={() => {
                  setMoveSource(record);
                  moveForm.resetFields();
                }}
              >
                {t('accounts.move')}
              </Button>
            </>
          ) : null}
        </Space>
      ),
    },
  ];

  const parentKind = selectedKind ?? editing?.kind;
  const parentDomain = selectedDomain ?? editing?.domain;
  const expenseArticle = parentKind === AccountKind.Article && parentDomain === AccountDomain.Expense;
  const parentOptions = accounts
    .filter((account) => !editing || account.id !== editing.id)
    .filter((account) => !expenseArticle || isExpenseKindGroup(account) || account.id === editing?.parentAccountId)
    .map((account) => ({ value: account.id, label: account.name }));

  return (
    <div className="hb-page">
      <Typography.Title level={3} style={{ margin: 0 }}>
        {t('accounts.title')}
      </Typography.Title>
      <Card>
        <div className="hb-toolbar" style={{ marginBottom: 16 }}>
          <Button
            type="primary"
            icon={<PlusOutlined />}
            onClick={() => {
              setEditing(null);
              setModalOpen(true);
            }}
          >
            {t('accounts.add')}
          </Button>
          <Select<AccountKind>
            allowClear
            placeholder={t('accounts.kind')}
            value={filterKind}
            onChange={setFilterKind}
            style={{ width: 180 }}
            options={accountKindOptions.map((value) => ({
              value,
              label: t(accountKindKeys[value]),
            }))}
          />
          <Select<AccountDomain>
            allowClear
            placeholder={t('accounts.domain')}
            value={filterDomain}
            onChange={setFilterDomain}
            style={{ width: 200 }}
            options={accountDomainOptions.map((value) => ({
              value,
              label: t(accountDomainKeys[value]),
            }))}
          />
          <Button onClick={() => void invalidateAll()}>{t('common.refresh')}</Button>
        </div>
        {query.isError ? (
          <Alert type="error" showIcon message={getErrorMessage(query.error)} />
        ) : null}
        <Table<AccountRow>
          rowKey="id"
          columns={columns}
          dataSource={rows}
          loading={query.isPending}
          pagination={false}
          scroll={{ x: 1000 }}
          expandable={{ defaultExpandAllRows: true }}
        />
      </Card>

      <Modal
        open={modalOpen}
        title={editing ? t('accounts.edit') : t('accounts.add')}
        okText={t('common.save')}
        cancelText={t('common.cancel')}
        confirmLoading={saving}
        onOk={() => form.submit()}
        onCancel={() => {
          if (!saving) setModalOpen(false);
        }}
        destroyOnHidden
      >
        {formError && <Alert type="error" showIcon message={formError} style={{ marginBottom: 16 }} />}
        <Form<AccountFormValues> form={form} layout="vertical" onFinish={submitAccount}>
          <Form.Item
            name="code"
            label={t('accounts.code')}
            rules={[{ required: true, message: t('accounts.codeRequired') }]}
          >
            <Input />
          </Form.Item>
          <Form.Item
            name="name"
            label={t('accounts.name')}
            rules={[{ required: true, message: t('accounts.nameRequired') }]}
          >
            <Input />
          </Form.Item>
          <Form.Item name="description" label={t('accounts.description')}>
            <Input />
          </Form.Item>
          <Form.Item name="kind" label={t('accounts.kind')} rules={[{ required: true }]}>
            <Select
              options={accountKindOptions.map((value) => ({
                value,
                label: t(accountKindKeys[value]),
              }))}
            />
          </Form.Item>
          <Form.Item name="domain" label={t('accounts.domain')} rules={[{ required: true }]}>
            <Select
              options={accountDomainOptions.map((value) => ({
                value,
                label: t(accountDomainKeys[value]),
              }))}
            />
          </Form.Item>
          <Form.Item name="parentAccountId" label={t('accounts.parent')}>
            <Select allowClear placeholder={t('accounts.noParent')} options={parentOptions} showSearch optionFilterProp="label" />
          </Form.Item>
          <Form.Item name="currencyCode" label={t('accounts.currencyCode')}>
            <Input />
          </Form.Item>
        </Form>
      </Modal>

      <Modal
        open={mergeSource !== null}
        title={t('accounts.mergeTitle')}
        okText={t('accounts.merge')}
        cancelText={t('common.cancel')}
        confirmLoading={saving}
        onOk={() => mergeForm.submit()}
        onCancel={() => {
          if (!saving) setMergeSource(null);
        }}
        destroyOnHidden
      >
        <Form form={mergeForm} layout="vertical" onFinish={submitMerge}>
          <Form.Item label={t('accounts.mergeSource')}>
            <Typography.Text>{mergeSource ? accountLabel(mergeSource) : ''}</Typography.Text>
          </Form.Item>
          <Form.Item
            name="destinationId"
            label={t('accounts.mergeDestination')}
            rules={[{ required: true, message: t('accounts.mergeDestinationRequired') }]}
          >
            <Select
              showSearch
              optionFilterProp="label"
              options={expenseArticles
                .filter((a) => a.id !== mergeSource?.id)
                 .map((a) => ({ value: a.id, label: a.name }))}
            />
          </Form.Item>
        </Form>
      </Modal>

      <Modal
        open={moveSource !== null}
        title={t('accounts.moveTitle')}
        okText={t('accounts.move')}
        cancelText={t('common.cancel')}
        confirmLoading={saving}
        onOk={() => moveForm.submit()}
        onCancel={() => {
          if (!saving) setMoveSource(null);
        }}
        destroyOnHidden
      >
        <Form form={moveForm} layout="vertical" onFinish={submitMove}>
          <Form.Item label={t('accounts.mergeSource')}>
            <Typography.Text>{moveSource ? accountLabel(moveSource) : ''}</Typography.Text>
          </Form.Item>
          <Form.Item
            name="groupId"
            label={t('accounts.moveGroup')}
            rules={[{ required: true, message: t('accounts.moveGroupRequired') }]}
          >
            <Select
              showSearch
              optionFilterProp="label"
               options={expenseGroups
                 .filter(isExpenseKindGroup)
                 .map((a) => ({ value: a.id, label: a.name }))}
            />
          </Form.Item>
        </Form>
      </Modal>
    </div>
  );
}
