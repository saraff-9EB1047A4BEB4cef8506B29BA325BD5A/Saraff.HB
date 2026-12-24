import { useState } from 'react';
import { Navigate, useNavigate } from 'react-router-dom';
import { Alert, Button, Card, Select, Space, Spin, Typography } from 'antd';
import { useTranslation } from 'react-i18next';
import { useAuth } from '../auth/AuthContext';
import { LanguageSwitcher } from '../app/LanguageSwitcher';

export function SelectTablespacePage() {
  const { t } = useTranslation();
  const auth = useAuth();
  const navigate = useNavigate();
  const [selected, setSelected] = useState<string | undefined>();
  const selectedTablespace = selected ?? auth.tablespaces[0];

  if (auth.status === 'initializing') {
    return (
      <div className="hb-center">
        <Spin size="large" />
      </div>
    );
  }
  if (auth.status === 'anonymous') return <Navigate to="/login" replace />;
  if (auth.status === 'authenticated') return <Navigate to="/" replace />;

  const onContinue = () => {
    if (!selectedTablespace) return;
    auth.selectTablespace(selectedTablespace);
    navigate('/', { replace: true });
  };

  return (
    <div className="hb-center">
      <Card className="hb-card">
        <div className="hb-card-lang">
          <LanguageSwitcher width={130} />
        </div>
        <Typography.Title level={3} style={{ textAlign: 'center', marginTop: 0 }}>
          {t('auth.selectTablespaceTitle')}
        </Typography.Title>
        {auth.tablespaces.length === 0 ? (
          <Alert
            type="warning"
            showIcon
            message={t('auth.noTablespaces')}
            style={{ marginBottom: 16 }}
          />
        ) : (
          <div className="hb-stack">
            <Typography.Text type="secondary">{t('auth.selectTablespace')}</Typography.Text>
            <Select
              aria-label={t('auth.selectTablespace')}
              value={selectedTablespace}
              onChange={setSelected}
              placeholder={t('auth.selectTablespacePlaceholder')}
              options={auth.tablespaces.map((item) => ({ value: item, label: item }))}
              className="hb-full-width"
            />
          </div>
        )}
        <Space direction="vertical" className="hb-full-width" style={{ marginTop: 20 }}>
          <Button type="primary" block disabled={!selectedTablespace} onClick={onContinue}>
            {t('auth.login')}
          </Button>
          <Button
            block
            onClick={() => {
              auth.logout();
              navigate('/login', { replace: true });
            }}
          >
            {t('auth.logout')}
          </Button>
        </Space>
      </Card>
    </div>
  );
}
