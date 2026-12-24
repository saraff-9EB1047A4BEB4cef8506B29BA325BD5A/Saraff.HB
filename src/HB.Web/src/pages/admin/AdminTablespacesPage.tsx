import { useState } from 'react';
import { Alert, App, Button, Form, Input, Modal, Space, Table, Typography } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { PlusOutlined } from '@ant-design/icons';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/endpoints';
import { getErrorMessage } from '../../api/errors';
import type { AdminTablespace } from '../../api/types';

export function AdminTablespacesPage() {
  const { t } = useTranslation();
  const { message, modal } = App.useApp();
  const queryClient = useQueryClient();
  const [form] = Form.useForm<{ name: string }>();
  const [createOpen, setCreateOpen] = useState(false);
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);

  const query = useQuery({ queryKey: ['adminTablespaces'], queryFn: api.adminGetTablespaces });

  const invalidate = async () => {
    await Promise.all(
      ['adminTablespaces', 'adminAcl'].map((key) =>
        queryClient.invalidateQueries({ queryKey: [key] }),
      ),
    );
  };

  const createTablespace = async (values: { name: string }) => {
    setSaving(true);
    setFormError(null);
    try {
      await api.adminCreateTablespace(values.name.trim());
      message.success(t('admin.tablespaceCreated'));
      setCreateOpen(false);
      form.resetFields();
      await invalidate();
    } catch (error) {
      setFormError(getErrorMessage(error));
    } finally {
      setSaving(false);
    }
  };

  const deleteTablespace = (tablespace: AdminTablespace) => {
    modal.confirm({
      title: t('admin.tablespaceDeleteConfirm', { name: tablespace.name }),
      okText: t('common.delete'),
      okButtonProps: { danger: true },
      cancelText: t('common.cancel'),
      onOk: async () => {
        try {
          await api.adminDeleteTablespace(tablespace.id);
          message.success(t('admin.tablespaceDeleted'));
          await invalidate();
        } catch (error) {
          message.error(getErrorMessage(error));
        }
      },
    });
  };

  const columns: ColumnsType<AdminTablespace> = [
    { title: 'ID', dataIndex: 'id', key: 'id', width: 80 },
    { title: t('admin.tablespace'), dataIndex: 'name', key: 'name' },
    {
      title: t('common.actions'),
      key: 'actions',
      width: 160,
      render: (_, record) => (
        <Button size="small" danger onClick={() => deleteTablespace(record)}>
          {t('common.delete')}
        </Button>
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
            form.resetFields();
            setCreateOpen(true);
          }}
        >
          {t('admin.addTablespace')}
        </Button>
        <Button onClick={() => void query.refetch()}>{t('common.refresh')}</Button>
      </div>
      <Typography.Title level={5} style={{ margin: 0 }}>
        {t('admin.tablespaces')}
      </Typography.Title>
      {query.isError ? <Alert type="error" showIcon message={getErrorMessage(query.error)} /> : null}
      <Table<AdminTablespace>
        rowKey="id"
        size="small"
        columns={columns}
        dataSource={query.data ?? []}
        loading={query.isPending}
        pagination={false}
      />

      <Modal
        open={createOpen}
        title={t('admin.addTablespace')}
        okText={t('common.save')}
        cancelText={t('common.cancel')}
        confirmLoading={saving}
        onOk={() => form.submit()}
        onCancel={() => {
          if (!saving) setCreateOpen(false);
        }}
        destroyOnHidden
      >
        {formError && <Alert type="error" showIcon message={formError} style={{ marginBottom: 16 }} />}
        <Form form={form} layout="vertical" onFinish={createTablespace}>
          <Form.Item
            name="name"
            label={t('admin.tablespace')}
            rules={[{ required: true, message: t('admin.tablespaceNameRequired') }]}
          >
            <Input autoComplete="off" />
          </Form.Item>
        </Form>
      </Modal>
      <Space />
    </div>
  );
}
