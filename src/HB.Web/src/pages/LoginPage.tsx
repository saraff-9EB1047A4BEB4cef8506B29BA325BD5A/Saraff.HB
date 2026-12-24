import { useState } from 'react';
import { Navigate, useNavigate } from 'react-router-dom';
import { Alert, Button, Card, Form, Input, Spin, Typography } from 'antd';
import { LockOutlined, UserOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../api/endpoints';
import { getErrorMessage } from '../api/errors';
import { useAuth } from '../auth/AuthContext';
import { LanguageSwitcher } from '../app/LanguageSwitcher';
import { AppMark } from '../components/AppMark';

interface LoginFormValues {
  user: string;
  password: string;
}

export function LoginPage() {
  const { t } = useTranslation();
  const auth = useAuth();
  const navigate = useNavigate();
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const health = useQuery({
    queryKey: ['health'],
    queryFn: api.health,
    staleTime: 300_000,
    retry: false,
  });

  if (auth.status === 'initializing') {
    return (
      <div className="hb-center">
        <Spin size="large" />
      </div>
    );
  }
  if (auth.status === 'authenticated') return <Navigate to="/" replace />;
  if (auth.status === 'needs-tablespace') return <Navigate to="/select-tablespace" replace />;

  const onFinish = async (values: LoginFormValues) => {
    setLoading(true);
    setError(null);
    try {
      await auth.login(values.user.trim(), values.password);
      navigate('/', { replace: true });
    } catch (err) {
      setError(getErrorMessage(err));
    } finally {
      setLoading(false);
    }
  };

  return (
    <div className="hb-center">
      <Card className="hb-card">
        <div className="hb-card-lang">
          <LanguageSwitcher width={130} />
        </div>
        <AppMark size={48} className="hb-card-mark" />
        <Typography.Title level={3} style={{ textAlign: 'center', marginTop: 0 }}>
          {t('app.title')}
        </Typography.Title>
        <Typography.Paragraph type="secondary" style={{ textAlign: 'center' }}>
          {t('auth.loginTitle')}
        </Typography.Paragraph>
        {error && <Alert type="error" showIcon message={error} style={{ marginBottom: 16 }} />}
        <Form<LoginFormValues> layout="vertical" onFinish={onFinish} requiredMark={false}>
          <Form.Item
            name="user"
            label={t('auth.user')}
            rules={[{ required: true, message: t('auth.userRequired') }]}
          >
            <Input prefix={<UserOutlined />} autoComplete="username" autoFocus />
          </Form.Item>
          <Form.Item
            name="password"
            label={t('auth.password')}
            rules={[{ required: true, message: t('auth.passwordRequired') }]}
          >
            <Input.Password prefix={<LockOutlined />} autoComplete="current-password" />
          </Form.Item>
          <Button type="primary" htmlType="submit" block loading={loading}>
            {t('auth.login')}
          </Button>
        </Form>
        {health.data?.version ? (
          <Typography.Paragraph type="secondary" style={{ textAlign: 'center', marginTop: 16, marginBottom: 0 }}>
            {t('app.version', { version: health.data.version })}
          </Typography.Paragraph>
        ) : null}
      </Card>
    </div>
  );
}
