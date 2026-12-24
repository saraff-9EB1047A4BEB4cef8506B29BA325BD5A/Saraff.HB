import { useMemo, useState } from 'react';
import {
  Alert,
  App,
  Button,
  Form,
  Input,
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
import type { AdminMembership, AdminSubject } from '../../api/types';

export function AdminGroupsPage() {
  const { t } = useTranslation();
  const { message } = App.useApp();
  const queryClient = useQueryClient();
  const [createForm] = Form.useForm<{ name: string }>();
  const [createOpen, setCreateOpen] = useState(false);
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);
  const [groupId, setGroupId] = useState<number | undefined>();
  const [subjectId, setSubjectId] = useState<number | undefined>();

  const groupsQuery = useQuery({ queryKey: ['adminGroups'], queryFn: api.adminGetGroups });
  const usersQuery = useQuery({ queryKey: ['adminUsers'], queryFn: api.adminGetUsers });
  const membershipsQuery = useQuery({
    queryKey: ['adminMemberships'],
    queryFn: api.adminGetMemberships,
  });
  const groups = useMemo(() => groupsQuery.data ?? [], [groupsQuery.data]);
  const users = useMemo(() => usersQuery.data ?? [], [usersQuery.data]);
  const memberships = useMemo(() => membershipsQuery.data ?? [], [membershipsQuery.data]);

  const nameById = useMemo(() => {
    const map = new Map<number, string>();
    for (const item of [...users, ...groups]) map.set(item.id, item.name);
    return map;
  }, [users, groups]);

  const subjects: AdminSubject[] = useMemo(() => {
    const map = new Map<number, string>();
    for (const item of [...users, ...groups]) map.set(item.id, item.name);
    return [...map.entries()].map(([id, name]) => ({ id, name }));
  }, [users, groups]);

  const invalidate = async () => {
    await Promise.all(
      ['adminGroups', 'adminUsers', 'adminMemberships', 'adminAcl'].map((key) =>
        queryClient.invalidateQueries({ queryKey: [key] }),
      ),
    );
  };

  const createGroup = async (values: { name: string }) => {
    setSaving(true);
    setFormError(null);
    try {
      await api.adminCreateGroup(values.name.trim());
      message.success(t('admin.groupCreated'));
      setCreateOpen(false);
      createForm.resetFields();
      await invalidate();
    } catch (error) {
      setFormError(getErrorMessage(error));
    } finally {
      setSaving(false);
    }
  };

  const deleteSubject = async (subject: AdminSubject) => {
    try {
      await api.adminDeleteSubject(subject.id);
      message.success(t('admin.subjectDeleted'));
      await invalidate();
    } catch (error) {
      message.error(getErrorMessage(error));
    }
  };

  const addMembership = async () => {
    if (groupId === undefined || subjectId === undefined) return;
    try {
      await api.adminAddMembership(groupId, subjectId);
      message.success(t('admin.membershipAdded'));
      setSubjectId(undefined);
      await invalidate();
    } catch (error) {
      message.error(getErrorMessage(error));
    }
  };

  const removeMembership = async (membership: AdminMembership) => {
    try {
      await api.adminRemoveMembership(membership.id);
      message.success(t('admin.membershipRemoved'));
      await invalidate();
    } catch (error) {
      message.error(getErrorMessage(error));
    }
  };

  const groupColumns: ColumnsType<AdminSubject> = [
    { title: 'ID', dataIndex: 'id', key: 'id', width: 80 },
    { title: t('admin.name'), dataIndex: 'name', key: 'name' },
    {
      title: t('common.actions'),
      key: 'actions',
      width: 140,
      render: (_, record) => (
        <Popconfirm
          title={t('admin.deleteSubjectConfirm', { name: record.name })}
          okText={t('common.delete')}
          cancelText={t('common.cancel')}
          onConfirm={() => deleteSubject(record)}
        >
          <Button size="small" danger>
            {t('common.delete')}
          </Button>
        </Popconfirm>
      ),
    },
  ];

  const membershipColumns: ColumnsType<AdminMembership> = [
    {
      title: t('admin.group'),
      dataIndex: 'groupId',
      key: 'groupId',
      render: (value: number) => nameById.get(value) ?? `#${value}`,
    },
    {
      title: t('admin.subject'),
      dataIndex: 'subjectId',
      key: 'subjectId',
      render: (value: number) => nameById.get(value) ?? `#${value}`,
    },
    {
      title: t('common.actions'),
      key: 'actions',
      width: 140,
      render: (_, record) => (
        <Button size="small" danger onClick={() => void removeMembership(record)}>
          {t('common.delete')}
        </Button>
      ),
    },
  ];

  const error = groupsQuery.error ?? usersQuery.error ?? membershipsQuery.error;

  return (
    <div className="hb-stack" style={{ gap: 24 }}>
      {error ? <Alert type="error" showIcon message={getErrorMessage(error)} /> : null}
      <div className="hb-stack" style={{ gap: 12 }}>
        <div className="hb-toolbar">
          <Button
            type="primary"
            icon={<PlusOutlined />}
            onClick={() => {
              setFormError(null);
              createForm.resetFields();
              setCreateOpen(true);
            }}
          >
            {t('admin.addGroup')}
          </Button>
          <Button
            onClick={() => {
              void groupsQuery.refetch();
              void usersQuery.refetch();
              void membershipsQuery.refetch();
            }}
          >
            {t('common.refresh')}
          </Button>
        </div>
        <Typography.Title level={5} style={{ margin: 0 }}>
          {t('admin.groupsTitle')}
        </Typography.Title>
        <Table<AdminSubject>
          rowKey="id"
          size="small"
          columns={groupColumns}
          dataSource={groups}
          loading={groupsQuery.isPending}
          pagination={false}
        />
      </div>

      <div className="hb-stack" style={{ gap: 12 }}>
        <Typography.Title level={5} style={{ margin: 0 }}>
          {t('admin.membershipsTitle')}
        </Typography.Title>
        <Space wrap>
          <Select<number>
            placeholder={t('admin.group')}
            value={groupId}
            onChange={setGroupId}
            style={{ width: 220 }}
            options={groups.map((g) => ({ value: g.id, label: g.name }))}
          />
          <Select<number>
            placeholder={t('admin.subject')}
            value={subjectId}
            onChange={setSubjectId}
            showSearch
            optionFilterProp="label"
            style={{ width: 220 }}
            options={subjects.map((s) => ({ value: s.id, label: s.name }))}
          />
          <Button
            type="primary"
            disabled={groupId === undefined || subjectId === undefined}
            onClick={() => void addMembership()}
          >
            {t('admin.addMembership')}
          </Button>
        </Space>
        <Table<AdminMembership>
          rowKey="id"
          size="small"
          columns={membershipColumns}
          dataSource={memberships}
          loading={membershipsQuery.isPending}
          pagination={false}
        />
      </div>

      <Modal
        open={createOpen}
        title={t('admin.addGroup')}
        okText={t('common.save')}
        cancelText={t('common.cancel')}
        confirmLoading={saving}
        onOk={() => createForm.submit()}
        onCancel={() => {
          if (!saving) setCreateOpen(false);
        }}
        destroyOnHidden
      >
        {formError && <Alert type="error" showIcon message={formError} style={{ marginBottom: 16 }} />}
        <Form form={createForm} layout="vertical" onFinish={createGroup}>
          <Form.Item
            name="name"
            label={t('admin.name')}
            rules={[{ required: true, message: t('admin.nameRequired') }]}
          >
            <Input autoComplete="off" />
          </Form.Item>
        </Form>
      </Modal>
    </div>
  );
}
