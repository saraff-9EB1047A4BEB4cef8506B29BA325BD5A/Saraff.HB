import { useState } from 'react';
import {
  Alert,
  App,
  Button,
  Form,
  Input,
  Modal,
  Popconfirm,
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
import type { AdminSubject } from '../../api/types';

export function AdminUsersPage() {
  const { t } = useTranslation();
  const { message } = App.useApp();
  const queryClient = useQueryClient();
  const [createForm] = Form.useForm<{ name: string; password: string }>();
  const [resetForm] = Form.useForm<{ password: string }>();
  const [createOpen, setCreateOpen] = useState(false);
  const [resetTarget, setResetTarget] = useState<AdminSubject | null>(null);
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);

  const query = useQuery({ queryKey: ['adminUsers'], queryFn: api.adminGetUsers });

  const invalidate = async () => {
    await Promise.all(
      ['adminUsers', 'adminGroups', 'adminMemberships', 'adminAcl'].map((key) =>
        queryClient.invalidateQueries({ queryKey: [key] }),
      ),
    );
  };

  const createUser = async (values: { name: string; password: string }) => {
    setSaving(true);
    setFormError(null);
    try {
      await api.adminCreateUser(values.name.trim(), values.password);
      message.success(t('admin.userCreated'));
      setCreateOpen(false);
      createForm.resetFields();
      await invalidate();
    } catch (error) {
      setFormError(getErrorMessage(error));
    } finally {
      setSaving(false);
    }
  };

  const resetPassword = async (values: { password: string }) => {
    if (!resetTarget) return;
    setSaving(true);
    setFormError(null);
    try {
      await api.adminResetPassword(resetTarget.id, values.password);
      message.success(t('admin.passwordReset'));
      setResetTarget(null);
      resetForm.resetFields();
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

  const columns: ColumnsType<AdminSubject> = [
    { title: 'ID', dataIndex: 'id', key: 'id', width: 80 },
    { title: t('admin.name'), dataIndex: 'name', key: 'name' },
    {
      title: t('common.actions'),
      key: 'actions',
      width: 240,
      render: (_, record) => (
        <Space size="small">
          <Button
            size="small"
            onClick={() => {
              setFormError(null);
              resetForm.resetFields();
              setResetTarget(record);
            }}
          >
            {t('admin.resetPassword')}
          </Button>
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
        </Space>
      ),
    },
  ];

  return (
    <div className="hb-stack" style={{ gap: 16 }}>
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
          {t('admin.addUser')}
        </Button>
        <Button onClick={() => void query.refetch()}>{t('common.refresh')}</Button>
      </div>
      <Typography.Title level={5} style={{ margin: 0 }}>
        {t('admin.usersTitle')}
      </Typography.Title>
      {query.isError ? (
        <Alert type="error" showIcon message={getErrorMessage(query.error)} />
      ) : null}
      <Table<AdminSubject>
        rowKey="id"
        size="small"
        columns={columns}
        dataSource={query.data ?? []}
        loading={query.isPending}
        pagination={false}
      />

      <Modal
        open={createOpen}
        title={t('admin.addUser')}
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
        <Form form={createForm} layout="vertical" onFinish={createUser}>
          <Form.Item
            name="name"
            label={t('admin.name')}
            rules={[{ required: true, message: t('admin.nameRequired') }]}
          >
            <Input autoComplete="off" />
          </Form.Item>
          <Form.Item
            name="password"
            label={t('admin.password')}
            rules={[{ required: true, message: t('admin.passwordRequired') }]}
          >
            <Input.Password autoComplete="new-password" />
          </Form.Item>
        </Form>
      </Modal>

      <Modal
        open={resetTarget !== null}
        title={t('admin.resetPasswordTitle')}
        okText={t('common.save')}
        cancelText={t('common.cancel')}
        confirmLoading={saving}
        onOk={() => resetForm.submit()}
        onCancel={() => {
          if (!saving) setResetTarget(null);
        }}
        destroyOnHidden
      >
        {formError && <Alert type="error" showIcon message={formError} style={{ marginBottom: 16 }} />}
        <Form form={resetForm} layout="vertical" onFinish={resetPassword}>
          <Form.Item label={t('admin.user')}>
            <Typography.Text>{resetTarget?.name}</Typography.Text>
          </Form.Item>
          <Form.Item
            name="password"
            label={t('admin.newPassword')}
            rules={[{ required: true, message: t('admin.passwordRequired') }]}
          >
            <Input.Password autoComplete="new-password" />
          </Form.Item>
        </Form>
      </Modal>
    </div>
  );
}
