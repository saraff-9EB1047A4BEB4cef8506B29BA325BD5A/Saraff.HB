import { useMemo, useState } from 'react';
import {
  Alert,
  App,
  Button,
  Form,
  Modal,
  Popconfirm,
  Select,
  Space,
  Table,
  Typography,
} from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { PlusOutlined } from '@ant-design/icons';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/endpoints';
import { getErrorMessage } from '../../api/errors';
import type { AdminAcl } from '../../api/types';

interface GrantValues {
  subjectId: number;
  objectId: number;
}

export function AdminAclPage() {
  const { t } = useTranslation();
  const { message } = App.useApp();
  const queryClient = useQueryClient();
  const [form] = Form.useForm<GrantValues>();
  const [grantOpen, setGrantOpen] = useState(false);
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);

  const aclQuery = useQuery({ queryKey: ['adminAcl'], queryFn: api.adminGetAcl });
  const usersQuery = useQuery({ queryKey: ['adminUsers'], queryFn: api.adminGetUsers });
  const groupsQuery = useQuery({ queryKey: ['adminGroups'], queryFn: api.adminGetGroups });
  const tablespacesQuery = useQuery({
    queryKey: ['adminTablespaces'],
    queryFn: api.adminGetTablespaces,
  });

  const subjects = useMemo(() => {
    const map = new Map<number, string>();
    for (const item of [...(usersQuery.data ?? []), ...(groupsQuery.data ?? [])]) {
      map.set(item.id, item.name);
    }
    return [...map.entries()].map(([id, name]) => ({ value: id, label: name }));
  }, [usersQuery.data, groupsQuery.data]);
  const tablespaces = useMemo(
    () => (tablespacesQuery.data ?? []).map((item) => ({ value: item.id, label: item.name })),
    [tablespacesQuery.data],
  );
  const subjectName = useMemo(
    () => new Map(subjects.map((s) => [s.value, s.label])),
    [subjects],
  );
  const tablespaceName = useMemo(
    () => new Map(tablespaces.map((s) => [s.value, s.label])),
    [tablespaces],
  );

  const invalidate = async () => {
    await queryClient.invalidateQueries({ queryKey: ['adminAcl'] });
  };

  const grant = async (values: GrantValues) => {
    setSaving(true);
    setFormError(null);
    try {
      await api.adminGrantAcl(values.subjectId, values.objectId, 1);
      message.success(t('admin.granted'));
      setGrantOpen(false);
      form.resetFields();
      await invalidate();
    } catch (error) {
      setFormError(getErrorMessage(error));
    } finally {
      setSaving(false);
    }
  };

  const revoke = async (entry: AdminAcl) => {
    try {
      await api.adminRevokeAcl(entry.id);
      message.success(t('admin.revoked'));
      await invalidate();
    } catch (error) {
      message.error(getErrorMessage(error));
    }
  };

  const columns: ColumnsType<AdminAcl> = [
    {
      title: t('admin.aclSubject'),
      dataIndex: 'subjectId',
      key: 'subjectId',
      render: (value: number) => subjectName.get(value) ?? `#${value}`,
    },
    {
      title: t('admin.aclTablespace'),
      dataIndex: 'objectId',
      key: 'objectId',
      render: (value: number) => tablespaceName.get(value) ?? `#${value}`,
    },
    { title: t('admin.aclPermissions'), dataIndex: 'permissions', key: 'permissions', width: 120 },
    {
      title: t('common.actions'),
      key: 'actions',
      width: 180,
      render: (_, record) => (
        <Popconfirm
          title={t('admin.revoke')}
          okText={t('common.delete')}
          cancelText={t('common.cancel')}
          onConfirm={() => revoke(record)}
        >
          <Button size="small" danger>
            {t('admin.revoke')}
          </Button>
        </Popconfirm>
      ),
    },
  ];

  const error =
    aclQuery.error ?? usersQuery.error ?? groupsQuery.error ?? tablespacesQuery.error;

  return (
    <div className="hb-stack" style={{ gap: 16 }}>
      <div className="hb-toolbar">
        <Button
          type="primary"
          icon={<PlusOutlined />}
          onClick={() => {
            setFormError(null);
            form.resetFields();
            setGrantOpen(true);
          }}
        >
          {t('admin.grant')}
        </Button>
        <Button
          onClick={() => {
            void aclQuery.refetch();
            void usersQuery.refetch();
            void groupsQuery.refetch();
            void tablespacesQuery.refetch();
          }}
        >
          {t('common.refresh')}
        </Button>
      </div>
      <Typography.Title level={5} style={{ margin: 0 }}>
        {t('admin.acl')}
      </Typography.Title>
      {error ? <Alert type="error" showIcon message={getErrorMessage(error)} /> : null}
      <Table<AdminAcl>
        rowKey="id"
        size="small"
        columns={columns}
        dataSource={aclQuery.data ?? []}
        loading={aclQuery.isPending}
        pagination={false}
      />

      <Modal
        open={grantOpen}
        title={t('admin.grant')}
        okText={t('common.save')}
        cancelText={t('common.cancel')}
        confirmLoading={saving}
        onOk={() => form.submit()}
        onCancel={() => {
          if (!saving) setGrantOpen(false);
        }}
        destroyOnHidden
      >
        {formError && <Alert type="error" showIcon message={formError} style={{ marginBottom: 16 }} />}
        <Form form={form} layout="vertical" onFinish={grant}>
          <Form.Item
            name="subjectId"
            label={t('admin.aclSubject')}
            rules={[{ required: true, message: t('admin.subjectRequired') }]}
          >
            <Select showSearch optionFilterProp="label" options={subjects} />
          </Form.Item>
          <Form.Item
            name="objectId"
            label={t('admin.aclTablespace')}
            rules={[{ required: true, message: t('admin.tablespaceNameRequired') }]}
          >
            <Select options={tablespaces} />
          </Form.Item>
          <Space />
        </Form>
      </Modal>
    </div>
  );
}
