import { Navigate, Outlet } from 'react-router-dom';
import { Result, Spin } from 'antd';
import { useTranslation } from 'react-i18next';
import { useAuth } from './AuthContext';

export function RequireAuth() {
  const auth = useAuth();
  if (auth.status === 'initializing') {
    return (
      <div className="hb-center">
        <Spin size="large" />
      </div>
    );
  }
  if (auth.status === 'anonymous') return <Navigate to="/login" replace />;
  if (auth.status === 'needs-tablespace') return <Navigate to="/select-tablespace" replace />;
  return <Outlet />;
}

export function RequireRoot() {
  const auth = useAuth();
  const { t } = useTranslation();
  if (!auth.isRoot) {
    return (
      <Result status="403" title={t('forbidden.title')} subTitle={t('forbidden.details')} />
    );
  }
  return <Outlet />;
}
