import { Card, Tabs, Typography } from 'antd';
import { Outlet, useLocation, useNavigate } from 'react-router-dom';
import { useTranslation } from 'react-i18next';

export function AdminLayout() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const location = useLocation();
  const activeKey = location.pathname.split('/')[2] || 'users';

  const items = [
    { key: 'users', label: t('admin.users') },
    { key: 'groups', label: t('admin.groups') },
    { key: 'tablespaces', label: t('admin.tablespaces') },
    { key: 'acl', label: t('admin.acl') },
  ];

  return (
    <div className="hb-page">
      <Typography.Title level={3} style={{ margin: 0 }}>
        {t('admin.title')}
      </Typography.Title>
      <Card>
        <Tabs activeKey={activeKey} items={items} onChange={(key) => navigate(`/admin/${key}`)} />
        <Outlet />
      </Card>
    </div>
  );
}
